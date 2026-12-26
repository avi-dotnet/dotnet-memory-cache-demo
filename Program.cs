using MemoryCacheDemo.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new() { Title = ".NET Memory Cache Demo API", Version = "v1" });
});

// .NET built-in caching: no external server needed.
// IMemoryCache keeps live objects in this process; IDistributedCache here uses the
// in-memory implementation, so the same code can later point at Redis or SQL Server
// by swapping one registration.
builder.Services.AddMemoryCache(options =>
{
    options.SizeLimit = 1024; // entries declare a size; least-used entries are evicted first
});
builder.Services.AddDistributedMemoryCache();

builder.Services.AddSingleton<ProductRepository>();
builder.Services.AddSingleton<MemoryCacheService>();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();
app.MapGet("/", () => Results.Ok(new
{
    service = ".NET Memory Cache Demo API",
    docs = "/swagger",
    try = new[]
    {
        "GET /api/products", "GET /api/products/1", "GET /api/products/benchmark",
        "GET /api/cache/stats", "GET /api/cache/policies"
    }
}));

app.Run();
