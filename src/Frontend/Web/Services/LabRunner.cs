using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;
using OrderManagement.Contracts.Auth;
using OrderManagement.Contracts.Orders;
using OrderManagement.Contracts.Products;
using OrderManagement.SharedKernel.Security;

namespace OrderManagement.Web.Services;

/// <summary>
/// Runs the cases of the brief against the real API from the browser, as several users at once, and keeps
/// every request and answer so the page can show them. Each case creates its own product, so the numbers
/// are predictable and the other data is left alone.
/// </summary>
public sealed class LabRunner(HttpClient http)
{
    public const int MaxNumber = 1000;
    public const int MaxParallel = 20;
    private const string Address = "Jl. Merdeka No. 10, Bandung";
    private static readonly JsonSerializerOptions s_pretty = new(JsonSerializerOptions.Web) { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly List<LabAccount> _accounts = [];
    private long _signedInAt;
    private int _tokenSeconds;

    public IReadOnlyList<LabAccount> Accounts => _accounts;

    public IReadOnlyList<(string Title, Func<LabSettings, Task<LabOutcome>> Run)> Cases =>
    [
        ("Skenario A: stok terbatas, order bersamaan", StockRaceAsync),
        ("Skenario B: dua admin mengubah status bersamaan", StatusRaceAsync),
        ("Skenario C: Idempotency-Key yang sama bersamaan", SameKeyRaceAsync),
        ("Alur status sampai Delivered", LifecycleAsync),
        ("Cancel mengembalikan stok", CancelAsync),
        ("Validasi dan kode error", ErrorsAsync),
    ];

    private List<LabAccount> Customers => With(Permissions.OrdersCreate).Where(a => !a.User!.Permissions.Contains(Permissions.OrdersReadAll, StringComparer.Ordinal)).ToList();

    private List<LabAccount> Admins => With(Permissions.OrdersStatusConfirm, Permissions.OrdersStatusShip, Permissions.OrdersCancelAny);

    private LabAccount? StockKeeper => With(Permissions.ProductsManage).FirstOrDefault();

    /// <summary>Signs every account in. Tokens stay in memory and no cookie is set, so the normal session is untouched.</summary>
    public async Task SignInAsync(IEnumerable<string> emails, string password)
    {
        ArgumentNullException.ThrowIfNull(emails);
        _accounts.Clear();
        _signedInAt = Stopwatch.GetTimestamp();
        _tokenSeconds = int.MaxValue;
        foreach (var email in emails)
        {
            using var response = await http.PostAsJsonAsync("auth/login", new LoginRequest(email, password));
            if (response.IsSuccessStatusCode)
            {
                var session = await response.Content.ReadFromJsonAsync<AuthResponse>(JsonSerializerOptions.Web);
                _accounts.Add(new LabAccount(email, session!.AccessToken, session.User, Error: null));
                _tokenSeconds = Math.Min(_tokenSeconds, session.ExpiresIn);
            }
            else
            {
                var error = await ApiError.ReadAsync(response);
                _accounts.Add(new LabAccount(email, Token: null, User: null, $"{error.Status} {error.Code}"));
            }
        }
    }

    /// <summary>
    /// What stands in the way of a meaningful run with these numbers and the accounts signed in so far.
    /// Nothing runs while there is an error; a warning only says what a case will not show.
    /// </summary>
    public (IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings) Validate(LabSettings s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var errors = new List<string>();
        var warnings = new List<string>();
        void Require(bool ok, string message)
        {
            if (!ok)
            {
                errors.Add(message);
            }
        }

        Require(s.Stock is >= 1 and <= MaxNumber, $"Stok awal harus antara 1 dan {MaxNumber}.");
        Require(s.Quantity is >= 1 and <= MaxNumber, $"Unit per order harus antara 1 dan {MaxNumber}.");
        Require(s.Parallel is >= 2 and <= MaxParallel, $"Request bersamaan harus antara 2 dan {MaxParallel}.");
        Require(s.Quantity <= s.Stock, $"Unit per order ({s.Quantity}) melebihi stok awal ({s.Stock}): tidak ada order yang bisa dibuat.");

        var signedIn = _accounts.Count(a => a.Token is not null);
        if (signedIn == 0)
        {
            errors.Add("Belum ada akun yang login. Isi password, lalu klik Login dan isi token.");
            return (errors, warnings);
        }

        Require(Stopwatch.GetElapsedTime(_signedInAt).TotalSeconds < _tokenSeconds - 30, "Token sudah kedaluwarsa. Klik Login dan isi token lagi.");
        Require(Customers.Count > 0, "Tidak ada akun customer (izin membuat order) yang berhasil login.");
        Require(Admins.Count > 0, "Tidak ada akun admin (izin konfirmasi, kirim, dan cancel) yang berhasil login.");
        Require(StockKeeper is not null, "Tidak ada akun pengelola produk (izin products.manage) yang berhasil login: produk uji tidak bisa dibuat.");

        if (_accounts.Count > signedIn)
        {
            warnings.Add($"{_accounts.Count - signedIn} akun gagal login dan tidak dipakai.");
        }

        if (Admins.Count == 1)
        {
            warnings.Add("Hanya satu admin yang login: Skenario B mengirim kedua perubahan sebagai admin yang sama.");
        }

        if (Customers.Count == 1)
        {
            warnings.Add("Hanya satu customer yang login: semua order Skenario A dikirim sebagai customer yang sama.");
        }

        if (s.Quantity >= 1 && s.Stock >= (long)s.Quantity * s.Parallel)
        {
            warnings.Add($"Stok {s.Stock} cukup untuk semua {s.Parallel} order: Skenario A tidak akan menunjukkan penolakan. Kecilkan stok atau tambah request.");
        }

        return (errors, warnings);
    }

    private Task<LabOutcome> StockRaceAsync(LabSettings s) => RunAsync("Skenario A: stok terbatas, order bersamaan", s.Stock, async scene =>
    {
        var customers = Customers;
        var replies = await Task.WhenAll(Enumerable.Range(0, s.Parallel).Select(i =>
        {
            var customer = customers[i % customers.Count];
            return scene.SendAsync($"Order {i + 1} ({s.Quantity} unit)", customer, HttpMethod.Post, "orders", Order(customer, scene.Product, s.Quantity), key: NewKey());
        }));
        var stock = await scene.StockAsync();

        var expected = Math.Min(s.Parallel, s.Stock / s.Quantity);
        var created = replies.Count(r => r.Status == 201);
        var refused = replies.Count(r => r.Status == 422);
        scene.Check($"Order diterima (201): {created}, harapan {expected}", created == expected);
        scene.Check($"Order ditolak 422 INSUFFICIENT_STOCK: {refused}, harapan {s.Parallel - expected}", refused == s.Parallel - expected);
        scene.Check($"Stok {s.Stock} → {Show(stock)}, harapan {s.Stock - (expected * s.Quantity)}; tidak pernah minus", stock == s.Stock - (expected * s.Quantity));
    });

    private Task<LabOutcome> StatusRaceAsync(LabSettings s) => RunAsync("Skenario B: dua admin mengubah status bersamaan", s.Stock, async scene =>
    {
        var admins = Admins;
        var quantity = Math.Min(s.Quantity, s.Stock);
        var order = await scene.CreateOrderAsync(Customers[0], quantity);
        if (order is not { } id)
        {
            return;
        }

        var confirmed = await scene.SendAsync("Konfirmasi", admins[0], HttpMethod.Patch, $"orders/{id}/status", new UpdateOrderStatusRequest(OrderStatuses.Confirmed), expect: 200);
        var version = confirmed.Int("version");
        var replies = await Task.WhenAll(Enumerable.Range(0, s.Parallel).Select(i =>
        {
            var admin = admins[i % admins.Count];
            return i % 2 == 0
                ? scene.SendAsync("Ubah ke Shipped", admin, HttpMethod.Patch, $"orders/{id}/status", new UpdateOrderStatusRequest(OrderStatuses.Shipped), ifMatch: version)
                : scene.SendAsync("Cancel", admin, HttpMethod.Post, $"orders/{id}/cancel", ifMatch: version);
        }));
        var final = await scene.SendAsync("Baca status akhir", admins[0], HttpMethod.Get, $"orders/{id}", expect: 200);
        var stock = await scene.StockAsync();

        var won = replies.Count(r => r.Status == 200);
        var lost = replies.Count(r => r.Status == 409);
        var status = final.Text("status");
        scene.Check($"Perubahan yang menang (200): {won}, harapan 1", won == 1);
        scene.Check($"Ditolak 409 CONCURRENCY_CONFLICT: {lost}, harapan {s.Parallel - 1}", lost == s.Parallel - 1);
        var expectedStock = string.Equals(status, OrderStatuses.Cancelled, StringComparison.Ordinal) ? s.Stock : s.Stock - quantity;
        scene.Check($"Status akhir {status}; stok {s.Stock} → {Show(stock)}, harapan {expectedStock} (kembali hanya bila Cancelled yang menang)", stock == expectedStock);
    });

    private Task<LabOutcome> SameKeyRaceAsync(LabSettings s) => RunAsync("Skenario C: Idempotency-Key yang sama bersamaan", s.Stock, async scene =>
    {
        var customer = Customers[0];
        var quantity = Math.Min(s.Quantity, s.Stock);
        var key = NewKey();
        var replies = await Task.WhenAll(Enumerable.Range(0, s.Parallel).Select(i =>
            scene.SendAsync($"Submit {i + 1}, key sama", customer, HttpMethod.Post, "orders", Order(customer, scene.Product, quantity), key)));
        var stock = await scene.StockAsync();

        var created = replies.Count(r => r.Status == 201);
        var ids = replies.Select(r => r.Id).Distinct().ToList();
        var replayed = replies.Count(r => r.Replayed);
        scene.Check($"Request dijawab 201: {created}, harapan {s.Parallel}", created == s.Parallel);
        scene.Check($"Order yang terbentuk: {ids.Count}, harapan 1 (id sama di semua jawaban)", ids.Count == 1 && ids[0] is not null);
        scene.Check($"Jawaban bertanda Idempotent-Replayed: {replayed}, harapan {s.Parallel - 1}", replayed == s.Parallel - 1);
        scene.Check($"Stok {s.Stock} → {Show(stock)}, harapan {s.Stock - quantity}: terpotong sekali", stock == s.Stock - quantity);
    });

    private Task<LabOutcome> LifecycleAsync(LabSettings s) => RunAsync("Alur status sampai Delivered", s.Stock, async scene =>
    {
        var admin = Admins[0];
        var quantity = Math.Min(s.Quantity, s.Stock);
        if (await scene.CreateOrderAsync(Customers[0], quantity) is not { } id)
        {
            return;
        }

        foreach (var status in (string[])[OrderStatuses.Confirmed, OrderStatuses.Shipped, OrderStatuses.Delivered])
        {
            await scene.SendAsync($"Ubah ke {status}", admin, HttpMethod.Patch, $"orders/{id}/status", new UpdateOrderStatusRequest(status), expect: 200);
        }

        await scene.SendAsync("Cancel setelah Delivered", admin, HttpMethod.Post, $"orders/{id}/cancel", expect: 422);
        var final = await scene.SendAsync("Ubah Delivered ke Confirmed", admin, HttpMethod.Patch, $"orders/{id}/status", new UpdateOrderStatusRequest(OrderStatuses.Confirmed), expect: 422);
        var stock = await scene.StockAsync();
        scene.Check($"Delivered adalah status akhir: perubahan berikutnya dijawab {final.Text("code")}", final.Text("code") is not null);
        scene.Check($"Stok {s.Stock} → {Show(stock)}, harapan {s.Stock - quantity}", stock == s.Stock - quantity);
    });

    private Task<LabOutcome> CancelAsync(LabSettings s) => RunAsync("Cancel mengembalikan stok", s.Stock, async scene =>
    {
        var customer = Customers[0];
        var quantity = Math.Min(s.Quantity, s.Stock);
        if (await scene.CreateOrderAsync(customer, quantity) is not { } id)
        {
            return;
        }

        var afterOrder = await scene.StockAsync();
        await scene.SendAsync("Cancel oleh pemilik order", customer, HttpMethod.Post, $"orders/{id}/cancel", expect: 200);
        var afterCancel = await scene.StockAsync();
        await scene.SendAsync("Cancel kedua kali", customer, HttpMethod.Post, $"orders/{id}/cancel", expect: 422);
        var afterSecond = await scene.StockAsync();
        scene.Check($"Setelah order: stok {s.Stock} → {Show(afterOrder)}, harapan {s.Stock - quantity}", afterOrder == s.Stock - quantity);
        scene.Check($"Setelah cancel: stok {Show(afterCancel)}, harapan {s.Stock}", afterCancel == s.Stock);
        scene.Check($"Cancel kedua tidak menambah stok: {Show(afterSecond)}", afterSecond == s.Stock);
    });

    private Task<LabOutcome> ErrorsAsync(LabSettings s) => RunAsync("Validasi dan kode error", s.Stock, async scene =>
    {
        var customer = Customers[0];
        var admin = Admins[0];
        var quantity = Math.Min(s.Quantity, s.Stock);
        var key = NewKey();
        var replies = new List<Reply>
        {
            await scene.SendAsync("Order melebihi stok", customer, HttpMethod.Post, "orders", Order(customer, scene.Product, s.Stock + 1), NewKey(), expect: 422),
            await scene.SendAsync("Quantity 0", customer, HttpMethod.Post, "orders", Order(customer, scene.Product, 0), NewKey(), expect: 400),
            await scene.SendAsync("Tanpa Idempotency-Key", customer, HttpMethod.Post, "orders", Order(customer, scene.Product, quantity), expect: 400),
            await scene.SendAsync("Order yang tidak ada", admin, HttpMethod.Get, $"orders/{Guid.NewGuid()}", expect: 404),
            await scene.SendAsync("Tanpa token", actor: null, HttpMethod.Get, "orders", expect: 401),
        };
        var order = await scene.SendAsync("Order yang sah", customer, HttpMethod.Post, "orders", Order(customer, scene.Product, quantity), key, expect: 201);
        if (order.Id is { } id)
        {
            replies.Add(await scene.SendAsync("Key sama, isi berbeda", customer, HttpMethod.Post, "orders", Order(customer, scene.Product, quantity) with { ShippingAddress = "Alamat lain" }, key, expect: 422));
            replies.Add(await scene.SendAsync("Customer mencoba mengirim order", customer, HttpMethod.Patch, $"orders/{id}/status", new UpdateOrderStatusRequest(OrderStatuses.Shipped), expect: 403));
            replies.Add(await scene.SendAsync("Pending langsung ke Delivered", admin, HttpMethod.Patch, $"orders/{id}/status", new UpdateOrderStatusRequest(OrderStatuses.Delivered), expect: 422));
        }

        var stock = await scene.StockAsync();
        var uniform = replies.Count(r => r.Text("code") is not null && r.Text("correlationId") is not null && r.Int("status") == r.Status);
        scene.Check($"Error berformat sama (code, status, correlationId): {uniform} dari {replies.Count}", uniform == replies.Count);
        scene.Check($"Request yang ditolak tidak mengubah stok: {s.Stock} → {Show(stock)}, harapan {s.Stock - quantity}", stock == s.Stock - quantity);
    });

    private async Task<LabOutcome> RunAsync(string title, int stock, Func<Scene, Task> body)
    {
        var scene = new Scene(this);
        if (Customers.Count == 0 || Admins.Count == 0 || StockKeeper is null)
        {
            scene.Check("Butuh akun yang sudah login: minimal satu customer, satu admin, dan satu pengelola produk", ok: false);
            return scene.Outcome(title);
        }

        var name = $"LAB {Guid.NewGuid().ToString("N")[..8]}";
        var product = await scene.SendAsync($"Buat produk uji, stok {stock}", StockKeeper, HttpMethod.Post, "products", new CreateProductRequest(name, stock, 1000m), expect: 201);
        if (product.Id is { } id)
        {
            scene.Product = id;
            await body(scene);
        }

        return scene.Outcome(title);
    }

    private static CreateOrderRequest Order(LabAccount customer, Guid productId, int quantity) =>
        new(customer.User!.Id, [new CreateOrderItemRequest(productId, quantity)], Address);

    private static string NewKey() => Guid.NewGuid().ToString();

    private static string Show(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "?";

    private List<LabAccount> With(params string[] permissions) =>
        _accounts.Where(a => a.User is { } user && permissions.All(p => user.Permissions.Contains(p, StringComparer.Ordinal))).ToList();

    private async Task<Reply> SendAsync(
        List<LabCall> calls, string step, LabAccount? actor, HttpMethod method, string path, object? body, string? key, int? ifMatch, int? expect)
    {
        using var request = new HttpRequestMessage(method, path);
        var sent = new List<string>();
        if (actor?.Token is { } token)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            sent.Add($"Authorization: Bearer {token[..12]}…");
        }

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
            sent.Add($"Idempotency-Key: {key}");
        }

        if (ifMatch is { } version)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
            sent.Add($"If-Match: \"{version}\"");
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: JsonSerializerOptions.Web);
            sent.Add(JsonSerializer.Serialize(body, body.GetType(), s_pretty));
        }

        var watch = Stopwatch.StartNew();
        using var response = await http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        watch.Stop();

        JsonElement? json = null;
        try
        {
            json = text.Length == 0 ? null : JsonSerializer.Deserialize<JsonElement>(text);
        }
        catch (JsonException)
        {
            // Not from this API (a proxy error page, for instance): shown as it came.
        }

        var replayed = response.Headers.Contains("Idempotent-Replayed");
        var status = (int)response.StatusCode;
        calls.Add(new LabCall(
            step, actor?.Email ?? "(tanpa token)", method.Method, "/" + path, string.Join('\n', sent), status, expect,
            ShownHeaders(response, replayed), json is { } parsed ? JsonSerializer.Serialize(parsed, s_pretty) : text, watch.ElapsedMilliseconds));
        return new Reply(status, json, replayed);
    }

    private static string ShownHeaders(HttpResponseMessage response, bool replayed)
    {
        var headers = new List<string>();
        if (response.Headers.TryGetValues("X-Correlation-ID", out var correlation))
        {
            headers.Add($"X-Correlation-ID: {string.Join(',', correlation)}");
        }

        if (replayed)
        {
            headers.Add("Idempotent-Replayed: true");
        }

        if (response.Headers.ETag is { } etag)
        {
            headers.Add($"ETag: {etag}");
        }

        return string.Join('\n', headers);
    }

    private sealed record Reply(int Status, JsonElement? Json, bool Replayed)
    {
        public Guid? Id => Text("id") is { } id && Guid.TryParse(id, out var parsed) ? parsed : null;

        public string? Text(string name) => Property(name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

        public int? Int(string name) => Property(name) is { ValueKind: JsonValueKind.Number } value ? value.GetInt32() : null;

        private JsonElement? Property(string name) =>
            Json is { ValueKind: JsonValueKind.Object } json && json.TryGetProperty(name, out var value) ? value : null;
    }

    /// <summary>What one case has sent and concluded so far.</summary>
    private sealed class Scene(LabRunner lab)
    {
        private readonly List<LabCall> _calls = [];
        private readonly List<LabCheck> _checks = [];

        public Guid Product { get; set; }

        public void Check(string text, bool ok) => _checks.Add(new LabCheck(text, ok));

        public LabOutcome Outcome(string title) => new(title, _checks, _calls);

        public Task<Reply> SendAsync(string step, LabAccount? actor, HttpMethod method, string path, object? body = null, string? key = null, int? ifMatch = null, int? expect = null) =>
            lab.SendAsync(_calls, step, actor, method, path, body, key, ifMatch, expect);

        public async Task<Guid?> CreateOrderAsync(LabAccount customer, int quantity) =>
            (await SendAsync($"Buat order ({quantity} unit)", customer, HttpMethod.Post, "orders", Order(customer, Product, quantity), NewKey(), expect: 201)).Id;

        public async Task<int?> StockAsync() =>
            (await SendAsync("Baca stok", lab.StockKeeper, HttpMethod.Get, $"products/{Product}", expect: 200)).Int("stockQuantity");
    }
}
