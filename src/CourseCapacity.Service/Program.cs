
using CourseCapacity.Service.Services;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// Dang ky gRPC
builder.Services.AddGrpc();

// Cau hinh ket noi PostgreSQL
var connectionString = builder.Configuration
    .GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "Chua cau hinh ket noi PostgreSQL");

builder.Services.AddSingleton(
    NpgsqlDataSource.Create(connectionString));

var app = builder.Build();

// Dang ky Capacity gRPC Service
app.MapGrpcService<CapacityGrpcService>();

// API kiem tra service dang chay
app.MapGet("/", () =>
{
    return Results.Ok(new
    {
        service = "Course Capacity Service",
        status = "running"
    });
});

app.Run();
