using OrderManagement.Common.Infrastructure;
using OrderManagement.Database;
using OrderManagement.Orders.Infrastructure;
using OrderManagement.Products.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDatabase(builder.Configuration)
    .AddCommonModule()
    .AddProductsModule()
    .AddOrdersModule();

var app = builder.Build();
await app.RunAsync();
