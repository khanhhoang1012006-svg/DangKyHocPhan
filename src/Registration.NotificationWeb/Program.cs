using Registration.NotificationWeb.Hubs;
using Registration.NotificationWeb.Services;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.UseUrls("http://localhost:5500");

builder.Services.AddSignalR();

builder.Services.AddHttpClient("RegistrationApi", client =>
{
    client.BaseAddress = new Uri(
        builder.Configuration["RegistrationApi:BaseUrl"]
        ?? "http://localhost:5000");

    client.Timeout = TimeSpan.FromSeconds(20);
});

builder.Services.AddHostedService<RabbitMqNotificationService>();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapHub<CourseHub>("/hubs/courses");

app.MapGet("/health", () => Results.Ok(new
{
    service = "Registration Notification Web",
    status = "running"
}));

// Proxy REST API, giup website va backend cung origin.
app.MapGet("/api/courses", async (IHttpClientFactory factory) =>
{
    return await Forward(factory, HttpMethod.Get, "/courses");
});

app.MapGet("/api/courses/{id:int}",
    async (int id, IHttpClientFactory factory) =>
{
    return await Forward(factory, HttpMethod.Get, $"/courses/{id}");
});

app.MapGet("/api/students/{studentId:int}/registrations",
    async (int studentId, IHttpClientFactory factory) =>
{
    return await Forward(
        factory, HttpMethod.Get,
        $"/students/{studentId}/registrations");
});

app.MapPost("/api/registrations",
    async (HttpRequest request, IHttpClientFactory factory) =>
{
    using var reader = new StreamReader(request.Body);
    var body = await reader.ReadToEndAsync();

    return await Forward(
        factory, HttpMethod.Post, "/registrations", body);
});

app.MapDelete("/api/registrations/{id:int}",
    async (int id, IHttpClientFactory factory) =>
{
    return await Forward(
        factory, HttpMethod.Delete, $"/registrations/{id}");
});

app.Run();

static async Task<IResult> Forward(
    IHttpClientFactory factory,
    HttpMethod method,
    string path,
    string? body = null)
{
    try
    {
        var client = factory.CreateClient("RegistrationApi");

        using var request = new HttpRequestMessage(method, path);

        if (body is not null)
        {
            request.Content = new StringContent(
                body,
                System.Text.Encoding.UTF8,
                "application/json");
        }

        using var response = await client.SendAsync(request);
        var content = await response.Content.ReadAsStringAsync();

        var mediaType = response.Content.Headers.ContentType?.MediaType;

        return Results.Content(
            content,
            contentType: mediaType ?? "application/json",
            statusCode: (int)response.StatusCode);
    }
    catch (Exception)
    {
        return Results.Problem(
            "Registration API khong phan hoi. Kiem tra localhost:5000.",
            statusCode: 502);
    }
}
