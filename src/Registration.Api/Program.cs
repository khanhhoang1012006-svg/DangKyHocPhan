
using CourseCapacity.Grpc;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Registration.Api.Data;
using RegistrationModel = global::Registration.Api.Models.Registration;

var builder = WebApplication.CreateBuilder(args);

// Cau hinh PostgreSQL
builder.Services.AddDbContext<AppDbContext>(options =>
{
    var connectionString = builder.Configuration
        .GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException(
            "Chua cau hinh PostgreSQL");

    options.UseNpgsql(connectionString);
});

// Cau hinh gRPC Client
builder.Services.AddGrpcClient<CapacityService.CapacityServiceClient>(
    options =>
    {
        string address = builder.Configuration[
            "GrpcServices:CourseCapacity"]
            ?? throw new InvalidOperationException(
                "Chua cau hinh gRPC");

        options.Address = new Uri(address);
    });

var app = builder.Build();

// Kiem tra API
app.MapGet("/", () => Results.Ok(new
{
    message = "Course Registration API is running",
    version = "3.0",
    grpc = "Course Capacity Service"
}));

// Lay danh sach hoc phan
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
app.MapGet("/courses/{id:int}", async (
    int id, AppDbContext db) =>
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

// Kiem tra suc chua qua gRPC
app.MapGet("/grpc/check/{courseId:int}", async (
    int courseId,
    CapacityService.CapacityServiceClient grpc) =>
{
    if (courseId <= 0)
        return Results.BadRequest(new { message = "ID khong hop le" });

    try
    {
        var reply = await grpc.CheckCapacityAsync(
            new CapacityRequest { CourseId = courseId });

        return Results.Ok(new
        {
            courseId,
            reply.Success,
            reply.Message,
            reply.AvailableSeats
        });
    }
    catch (RpcException)
    {
        return Results.Json(
            new { message = "Loi ket noi Course Capacity Service" },
            statusCode: 503);
    }
});

// Dang ky hoc phan qua gRPC
app.MapPost("/registrations", async (
    CreateRegistrationRequest request,
    AppDbContext db,
    CapacityService.CapacityServiceClient grpc,
    ILogger<Program> logger) =>
{
    if (request.StudentId <= 0 || request.CourseId <= 0)
        return Results.BadRequest(new { message = "ID khong hop le" });

    if (!Guid.TryParse(request.OperationId, out _))
        return Results.BadRequest(new
        {
            message = "OperationId phai la mot GUID hop le"
        });

    await using var transaction =
        await db.Database.BeginTransactionAsync();

    // Khoa logic theo sinh vien va hoc phan
    await db.Database.ExecuteSqlInterpolatedAsync(
        $"SELECT pg_advisory_xact_lock({request.StudentId}, {request.CourseId})");

    bool studentExists = await db.Students
        .AnyAsync(s => s.Id == request.StudentId);

    if (!studentExists)
        return Results.NotFound(new { message = "Khong tim thay sinh vien" });

    bool courseExists = await db.Courses
        .AnyAsync(c => c.Id == request.CourseId);

    if (!courseExists)
        return Results.NotFound(new { message = "Khong tim thay hoc phan" });

    var existing = await db.Registrations
        .FirstOrDefaultAsync(r =>
            r.StudentId == request.StudentId &&
            r.CourseId == request.CourseId);

    if (existing?.Status == "Active")
        return Results.Conflict(new
        {
            message = "Sinh vien da dang ky hoc phan nay"
        });

    CapacityReply seatReply;

    try
    {
        seatReply = await grpc.ReserveSeatAsync(new SeatRequest
        {
            CourseId = request.CourseId,
            OperationId = request.OperationId
        });
    }
    catch (RpcException ex)
    {
        logger.LogError(ex,
            "Loi gRPC ReserveSeat. OperationId={OperationId}",
            request.OperationId);

        return Results.Json(new
        {
            message = "Khong xac dinh duoc ket qua giu cho",
            operationId = request.OperationId
        }, statusCode: 503);
    }

    if (!seatReply.Success)
        return Results.Conflict(new
        {
            message = seatReply.Message
        });

    try
    {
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

        await db.SaveChangesAsync();

        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO registration_outbox (event_id, event_type, registration_id, student_id, course_id) VALUES ({Guid.NewGuid()}, {"RegistrationCreated"}, {registration.Id}, {request.StudentId}, {request.CourseId})");

        await transaction.CommitAsync();

        return Results.Created(
            $"/registrations/{registration.Id}",
            new
            {
                registration.Id,
                registration.StudentId,
                registration.CourseId,
                registration.Status,
                operationId = request.OperationId,
                available = seatReply.AvailableSeats
            });
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Khong luu duoc dang ky");

        await transaction.RollbackAsync();

        try
        {
            var undo = await grpc.ReleaseSeatAsync(new SeatRequest
            {
                CourseId = request.CourseId,
                OperationId = "undo-" + Guid.NewGuid().ToString("N")
            });

            if (!undo.Success)
                logger.LogError(
                    "Khong bu duoc giu cho: {Message}",
                    undo.Message);
        }
        catch (RpcException undoError)
        {
            logger.LogError(undoError,
                "Loi khi bu giu cho. Can doi soat database.");
        }

        return Results.Json(new
        {
            message = "Loi luu dang ky. Can kiem tra trang thai giu cho.",
            operationId = request.OperationId
        }, statusCode: 500);
    }
});

// Huy dang ky qua gRPC
app.MapDelete("/registrations/{id:int}", async (
    int id,
    AppDbContext db,
    CapacityService.CapacityServiceClient grpc,
    ILogger<Program> logger) =>
{
    await using var transaction =
        await db.Database.BeginTransactionAsync();

    var current = await db.Registrations
        .AsNoTracking()
        .FirstOrDefaultAsync(r => r.Id == id);

    if (current is null)
        return Results.NotFound(new { message = "Khong tim thay dang ky" });

    await db.Database.ExecuteSqlInterpolatedAsync(
        $"SELECT pg_advisory_xact_lock({current.StudentId}, {current.CourseId})");

    var registration = await db.Registrations
        .FirstOrDefaultAsync(r => r.Id == id);

    if (registration is null)
        return Results.NotFound();

    if (registration.Status != "Active")
        return Results.Conflict(new
        {
            message = "Dang ky da duoc huy"
        });

    string operationId =
        $"release-{registration.Id}-{registration.CreatedAt.Ticks}";

    CapacityReply seatReply;

    try
    {
        seatReply = await grpc.ReleaseSeatAsync(new SeatRequest
        {
            CourseId = registration.CourseId,
            OperationId = operationId
        });
    }
    catch (RpcException ex)
    {
        logger.LogError(ex,
            "Loi gRPC ReleaseSeat. OperationId={OperationId}",
            operationId);

        return Results.Json(new
        {
            message = "Khong xac dinh duoc ket qua tra cho",
            operationId
        }, statusCode: 503);
    }

    if (!seatReply.Success)
        return Results.Conflict(new
        {
            message = seatReply.Message
        });

    try
    {
        registration.Status = "Cancelled";

        await db.SaveChangesAsync();

        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO registration_outbox (event_id, event_type, registration_id, student_id, course_id) VALUES ({Guid.NewGuid()}, {"RegistrationCancelled"}, {registration.Id}, {registration.StudentId}, {registration.CourseId})");

        await transaction.CommitAsync();

        return Results.NoContent();
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Khong luu duoc trang thai huy");

        await transaction.RollbackAsync();

        try
        {
            var undo = await grpc.ReserveSeatAsync(new SeatRequest
            {
                CourseId = registration.CourseId,
                OperationId = "undo-" + Guid.NewGuid().ToString("N")
            });

            if (!undo.Success)
                logger.LogError(
                    "Khong bu duoc tra cho: {Message}",
                    undo.Message);
        }
        catch (RpcException undoError)
        {
            logger.LogError(undoError,
                "Loi khi bu tra cho. Can doi soat database.");
        }

        return Results.Json(new
        {
            message = "Loi huy dang ky. Can kiem tra so cho.",
            operationId
        }, statusCode: 500);
    }
});

// Danh sach hoc phan sinh vien dang ky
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
        .Where(r => r.StudentId == studentId &&
                    r.Status == "Active")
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

public record CreateRegistrationRequest(
    int StudentId,
    int CourseId,
    string OperationId
);
