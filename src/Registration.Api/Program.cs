
using Microsoft.EntityFrameworkCore;
using Registration.Api.Data;
using RegistrationModel = global::Registration.Api.Models.Registration;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
{
    var connectionString = builder.Configuration
        .GetConnectionString("DefaultConnection");

    options.UseNpgsql(connectionString);
});

var app = builder.Build();

// Kiem tra API
app.MapGet("/", () => Results.Ok(new
{
    message = "Course Registration API is running",
    version = "2.0"
}));

// Danh sach hoc phan
app.MapGet("/courses", async (AppDbContext db) =>
{
    var courses = await db.Courses
        .AsNoTracking()
        .OrderBy(c => c.Id)
        .Select(c => new
        {
            c.Id,
            c.Code,
            c.Name,
            c.Capacity,
            Registered = c.RegisteredCount,
            Available = c.Capacity - c.RegisteredCount
        })
        .ToListAsync();

    return Results.Ok(courses);
});

// Chi tiet hoc phan
app.MapGet("/courses/{id:int}", async (int id, AppDbContext db) =>
{
    var course = await db.Courses
        .AsNoTracking()
        .Where(c => c.Id == id)
        .Select(c => new
        {
            c.Id,
            c.Code,
            c.Name,
            c.Capacity,
            Registered = c.RegisteredCount,
            Available = c.Capacity - c.RegisteredCount
        })
        .FirstOrDefaultAsync();

    return course is null
        ? Results.NotFound(new { message = "Khong tim thay hoc phan" })
        : Results.Ok(course);
});

// Dang ky hoc phan
app.MapPost("/registrations", async (
    CreateRegistrationRequest request,
    AppDbContext db) =>
{
    if (request.StudentId <= 0 || request.CourseId <= 0)
        return Results.BadRequest(new { message = "ID khong hop le" });

    await using var transaction =
        await db.Database.BeginTransactionAsync();

    // Khoa dong lop hoc phan de tranh vuot suc chua
    var course = await db.Courses
        .FromSqlInterpolated(
            $"SELECT * FROM courses WHERE \"Id\" = {request.CourseId} FOR UPDATE")
        .FirstOrDefaultAsync();

    if (course is null)
        return Results.NotFound(new { message = "Khong tim thay hoc phan" });

    bool studentExists = await db.Students
        .AnyAsync(s => s.Id == request.StudentId);

    if (!studentExists)
        return Results.NotFound(new { message = "Khong tim thay sinh vien" });

    var existing = await db.Registrations
        .FirstOrDefaultAsync(r =>
            r.StudentId == request.StudentId &&
            r.CourseId == request.CourseId);

    if (existing?.Status == "Active")
        return Results.Conflict(new { message = "Sinh vien da dang ky lop nay" });

    if (course.RegisteredCount >= course.Capacity)
        return Results.Conflict(new { message = "Lop hoc phan da day" });

    RegistrationModel registration;

    if (existing is not null)
    {
        existing.Status = "Active";
        existing.CreatedAt = DateTime.UtcNow;
        registration = existing;
    }
    else
    {
        registration = new RegistrationModel
        {
            StudentId = request.StudentId,
            CourseId = request.CourseId,
            Status = "Active",
            CreatedAt = DateTime.UtcNow
        };

        db.Registrations.Add(registration);
    }

    course.RegisteredCount++;

    await db.SaveChangesAsync();
    await transaction.CommitAsync();

    return Results.Created(
        $"/registrations/{registration.Id}",
        new
        {
            registration.Id,
            registration.StudentId,
            registration.CourseId,
            registration.Status,
            Available = course.Capacity - course.RegisteredCount
        });
});

// Huy dang ky hoc phan
app.MapDelete("/registrations/{id:int}", async (
    int id,
    AppDbContext db) =>
{
    await using var transaction =
        await db.Database.BeginTransactionAsync();

    var current = await db.Registrations
        .AsNoTracking()
        .FirstOrDefaultAsync(r => r.Id == id);

    if (current is null)
        return Results.NotFound(new { message = "Khong tim thay dang ky" });

    var course = await db.Courses
        .FromSqlInterpolated(
            $"SELECT * FROM courses WHERE \"Id\" = {current.CourseId} FOR UPDATE")
        .FirstOrDefaultAsync();

    if (course is null)
        return Results.NotFound(new { message = "Khong tim thay hoc phan" });

    var registration = await db.Registrations
        .FirstAsync(r => r.Id == id);

    if (registration.Status != "Active")
        return Results.Conflict(new { message = "Dang ky da duoc huy" });

    registration.Status = "Cancelled";
    course.RegisteredCount--;

    await db.SaveChangesAsync();
    await transaction.CommitAsync();

    return Results.NoContent();
});

// Danh sach hoc phan sinh vien da dang ky
app.MapGet("/students/{studentId:int}/registrations", async (
    int studentId,
    AppDbContext db) =>
{
    bool studentExists = await db.Students
        .AnyAsync(s => s.Id == studentId);

    if (!studentExists)
        return Results.NotFound(new { message = "Khong tim thay sinh vien" });

    var registrations = await db.Registrations
        .AsNoTracking()
        .Where(r => r.StudentId == studentId && r.Status == "Active")
        .OrderBy(r => r.Id)
        .Select(r => new
        {
            r.Id,
            r.StudentId,
            r.CourseId,
            CourseCode = r.Course.Code,
            CourseName = r.Course.Name,
            r.Status,
            r.CreatedAt
        })
        .ToListAsync();

    return Results.Ok(registrations);
});

app.Run();

public record CreateRegistrationRequest(int StudentId, int CourseId);
