using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using Npgsql;
using OrderManagement.Contracts.Orders;
using OrderManagement.Testing;
using OrderManagement.Testing.Fixtures;

namespace OrderManagement.LoadTests;

/// <summary>
/// A small closed-loop load run against the real application and a real PostgreSQL: a fixed number of
/// workers send requests back to back. It prints latency percentiles per scenario, the query plans of the
/// list filters, and checks afterwards that the data is still correct.
/// Run: <c>dotnet run -c Release --project tests/OrderManagement.LoadTests</c>.
/// </summary>
public static class Program
{
    private const int Workers = 32;
    private const int InitialStock = 100_000_000;
    private const int SeededOrders = 50_000;

    public static async Task<int> Main()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        await factory.ResetDatabaseAsync();
        var db = factory.Database;
        var (a, b) = (TestUsers.CustomerA.Id, TestUsers.CustomerB.Id);

        await SeedAsync(db, a, b);
        var products = await IdsAsync(db, "SELECT id FROM oms.products WHERE name LIKE 'Load product%'");
        var existing = await IdsAsync(db, $"SELECT id FROM oms.orders WHERE customer_id = '{a}' LIMIT 500");

        using var customer = await factory.CreateClientAsAsync(TestUsers.CustomerA);
        using var admin = await factory.CreateClientAsAsync(TestUsers.Admin1);
        CreateOrderRequest Order(params Guid[] productIds) => new(a, [.. productIds.Select(p => new CreateOrderItemRequest(p, 1))], "Jl. Contoh No. 1, Bandung");
        Task<HttpResponseMessage> Create(CreateOrderRequest order, string key) => SendAsync(customer, HttpMethod.Post, "/orders", order, key);

        // Warm-up, so the first measured requests do not pay for JIT and connection setup.
        await RunAsync("warm-up", 300, i => i % 2 == 0 ? Create(Order(products[0]), Key()) : SendAsync(customer, HttpMethod.Get, $"/orders/{existing[i % existing.Length]}"));
        factory.Logs.Clear();

        var results = new List<string>
        {
            await RunAsync("create_order_hot_product", 3000, _ => Create(Order(products[0]), Key())),
            await RunAsync("create_order_spread", 3000, i => Create(Order([.. Enumerable.Range(0, 1 + (i % 3)).Select(k => products[((i * 7) + (k * 13)) % products.Length])]), Key())),
            await RunAsync("read_mix (70% by id, 30% list)", 5000, i => i % 10 < 7
                ? SendAsync(customer, HttpMethod.Get, $"/orders/{existing[i % existing.Length]}")
                : SendAsync(customer, HttpMethod.Get, $"/orders?status=Pending&page={1 + (i % 20)}&pageSize=20")),
        };
        factory.Logs.Clear();

        var toMove = new Guid[500];
        await RunAsync("prepare orders", toMove.Length, async i =>
        {
            var response = await Create(Order(products[1 + (i % 10)]), Key());
            toMove[i] = (await response.Content.ReadFromJsonAsync<OrderResponse>())!.Id;
            return response;
        });
        results.Add(await RunAsync("status: Pending -> Confirmed", toMove.Length, i => SendAsync(admin, HttpMethod.Patch, $"/orders/{toMove[i]}/status", new UpdateOrderStatusRequest("Confirmed"))));
        results.Add(await RunAsync("status: Confirmed -> Shipped", toMove.Length, i => SendAsync(admin, HttpMethod.Patch, $"/orders/{toMove[i]}/status", new UpdateOrderStatusRequest("Shipped"))));

        // Retry storm: three in ten orders are sent three times with the same key.
        var logical = Enumerable.Range(0, 1500).SelectMany(j => Enumerable.Repeat(j, j % 10 < 3 ? 3 : 1)).ToArray();
        var keys = Enumerable.Range(0, 1500).Select(_ => Key()).ToArray();
        var ordersBefore = await db.ScalarAsync<long>("SELECT count(*) FROM oms.orders");
        results.Add(await RunAsync("retry_storm (30% sent 3x, same key)", logical.Length, i => Create(Order(products[20 + (logical[i] % 10)]), keys[logical[i]])));
        var createdInStorm = await db.ScalarAsync<long>("SELECT count(*) FROM oms.orders") - ordersBefore;

        await Console.Out.WriteLineAsync($"\n| Scenario | Requests | Req/s | p50 ms | p95 ms | p99 ms | 2xx | 4xx | 5xx |\n|---|---|---|---|---|---|---|---|---|\n{string.Join('\n', results)}");

        var negative = await db.ScalarAsync<long>("SELECT count(*) FROM oms.products WHERE stock_quantity < 0");
        var taken = await db.ScalarAsync<long>($"SELECT sum({InitialStock} - stock_quantity) FROM oms.products WHERE name LIKE 'Load product%'");
        var held = await db.ScalarAsync<long>(
            "SELECT sum(i.quantity) FROM oms.order_items i JOIN oms.orders o ON o.id = i.order_id WHERE i.product_name LIKE 'Load product%' AND o.status <> 'Cancelled'");
        await Console.Out.WriteLineAsync(
            $"\nChecks: negative stock rows = {negative}; units taken from stock = {taken}, units in open orders = {held}; " +
            $"retry storm created {createdInStorm} orders for {keys.Length} keys");

        await PrintQueryPlansAsync(db, a);
        return negative == 0 && taken == held && createdInStorm == keys.Length ? 0 : 1;
    }

    private static Task<int> SeedAsync(PostgresContainerFixture db, Guid a, Guid b) =>
        db.ExecuteAsync(
            $"""
            INSERT INTO oms.products (id, name, stock_quantity, price, version, created_at, updated_at)
            SELECT gen_random_uuid(), 'Load product ' || n, {InitialStock}, 1000 + n, 1, now(), now() FROM generate_series(1, 50) AS n;
            INSERT INTO oms.products (id, name, stock_quantity, price, version, created_at, updated_at)
            VALUES ('11111111-1111-1111-1111-111111111111', 'Seed product', 0, 1000, 1, now(), now());
            INSERT INTO oms.orders (id, customer_id, status, shipping_address, total_amount, version, created_at, updated_at)
            SELECT gen_random_uuid(), CASE WHEN n % 2 = 0 THEN '{a}'::uuid ELSE '{b}'::uuid END,
                   (ARRAY['Pending','Confirmed','Shipped','Delivered','Cancelled'])[1 + n % 5], 'Jl. Contoh No. ' || n, 1000, 1,
                   now() - make_interval(mins => n), now()
            FROM generate_series(1, {SeededOrders}) AS n;
            INSERT INTO oms.order_items (id, order_id, product_id, product_name, unit_price, quantity, line_total)
            SELECT gen_random_uuid(), id, '11111111-1111-1111-1111-111111111111', 'Seed product', 1000, 1, 1000 FROM oms.orders;
            ANALYZE oms.orders; ANALYZE oms.order_items;
            """);

    private static async Task PrintQueryPlansAsync(PostgresContainerFixture db, Guid a)
    {
        foreach (var (title, sql) in new[]
                 {
                     ("status + date range, newest first", $"SELECT id FROM oms.orders WHERE status = 'Pending' AND created_at >= now() - interval '7 days' ORDER BY created_at DESC, id DESC LIMIT 20"),
                     ("customerId, newest first, page 5", $"SELECT id FROM oms.orders WHERE customer_id = '{a}' ORDER BY created_at DESC, id DESC LIMIT 20 OFFSET 80"),
                     ("customerId + status + date range", $"SELECT id FROM oms.orders WHERE customer_id = '{a}' AND status = 'Shipped' AND created_at BETWEEN now() - interval '10 days' AND now() ORDER BY created_at DESC, id DESC LIMIT 20"),
                     ("count for the same filter", $"SELECT count(*) FROM oms.orders WHERE customer_id = '{a}' AND status = 'Shipped' AND created_at BETWEEN now() - interval '10 days' AND now()"),
                 })
        {
            await Console.Out.WriteLineAsync($"\n### {title}\n```\n{string.Join('\n', await LinesAsync(db, "EXPLAIN (ANALYZE, BUFFERS, COSTS OFF, TIMING OFF) " + sql))}\n```");
        }
    }

    private static string Key() => Guid.NewGuid().ToString();

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body = null, string? key = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await client.SendAsync(request);
    }

    /// <returns>One markdown table row.</returns>
    private static async Task<string> RunAsync(string name, int requests, Func<int, Task<HttpResponseMessage>> send)
    {
        var latencies = new double[requests];
        var statuses = new int[requests];
        int[] next = [-1];
        var started = Stopwatch.GetTimestamp();
        await Task.WhenAll(Enumerable.Range(0, Workers).Select(_ => Task.Run(async () =>
        {
            int i;
            while ((i = Interlocked.Increment(ref next[0])) < requests)
            {
                var sent = Stopwatch.GetTimestamp();
                using var response = await send(i);
                latencies[i] = Stopwatch.GetElapsedTime(sent).TotalMilliseconds;
                statuses[i] = (int)response.StatusCode;
            }
        })));
        var seconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
        Array.Sort(latencies);
        string Percentile(double p) => latencies[(int)Math.Min(requests - 1, Math.Ceiling(p * requests) - 1)].ToString("0.0", CultureInfo.InvariantCulture);
        int Count(int from, int to) => statuses.Count(s => s >= from && s < to);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"| {name} | {requests} | {requests / seconds:0} | {Percentile(0.50)} | {Percentile(0.95)} | {Percentile(0.99)} | {Count(200, 300)} | {Count(400, 500)} | {Count(500, 600)} |");
    }

    private static async Task<Guid[]> IdsAsync(PostgresContainerFixture db, string sql) => [.. (await LinesAsync(db, sql)).Select(Guid.Parse)];

    private static async Task<List<string>> LinesAsync(PostgresContainerFixture db, string sql)
    {
        await using var connection = new NpgsqlConnection(db.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var lines = new List<string>();
        while (await reader.ReadAsync())
        {
            lines.Add(reader.GetValue(0).ToString()!);
        }

        return lines;
    }
}
