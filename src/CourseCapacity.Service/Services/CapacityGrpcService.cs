
using CourseCapacity.Grpc;
using Grpc.Core;
using Npgsql;

namespace CourseCapacity.Service.Services;

public class CapacityGrpcService : CapacityService.CapacityServiceBase
{
    private readonly NpgsqlDataSource _dataSource;

    public CapacityGrpcService(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource;
    }

    // Kiem tra so cho con lai
    public override async Task<CapacityReply> CheckCapacity(
        CapacityRequest request,
        ServerCallContext context)
    {
        await using var connection =
            await _dataSource.OpenConnectionAsync(context.CancellationToken);

        await using var command = new NpgsqlCommand(
            """
            SELECT "Capacity" - "RegisteredCount"
            FROM courses
            WHERE "Id" = @courseId
            """,
            connection);

        command.Parameters.AddWithValue("courseId", request.CourseId);

        var result = await command.ExecuteScalarAsync(
            context.CancellationToken);

        if (result is null || result is DBNull)
        {
            return new CapacityReply
            {
                Success = false,
                Message = "Khong tim thay hoc phan",
                AvailableSeats = 0
            };
        }

        int available = Convert.ToInt32(result);

        return new CapacityReply
        {
            Success = available > 0,
            Message = available > 0 ? "Lop con cho" : "Lop da day",
            AvailableSeats = available
        };
    }

    // Giu cho khi dang ky
    public override Task<CapacityReply> ReserveSeat(
        SeatRequest request,
        ServerCallContext context)
    {
        return ChangeSeat(request, context, "Reserve");
    }

    // Tra cho khi huy dang ky
    public override Task<CapacityReply> ReleaseSeat(
        SeatRequest request,
        ServerCallContext context)
    {
        return ChangeSeat(request, context, "Release");
    }

    // Xu ly giu cho va tra cho
    private async Task<CapacityReply> ChangeSeat(
        SeatRequest request,
        ServerCallContext context,
        string action)
    {
        if (request.CourseId <= 0 ||
            string.IsNullOrWhiteSpace(request.OperationId))
        {
            return new CapacityReply
            {
                Success = false,
                Message = "Thong tin yeu cau khong hop le"
            };
        }

        await using var connection =
            await _dataSource.OpenConnectionAsync(context.CancellationToken);

        await using var transaction =
            await connection.BeginTransactionAsync(context.CancellationToken);

        // Khoa lop hoc phan khi xu ly
        await using var courseCommand = new NpgsqlCommand(
            """
            SELECT "Capacity", "RegisteredCount"
            FROM courses
            WHERE "Id" = @courseId
            FOR UPDATE
            """,
            connection,
            transaction);

        courseCommand.Parameters.AddWithValue(
            "courseId", request.CourseId);

        int capacity;
        int registered;

        await using (var reader = await courseCommand.ExecuteReaderAsync(
            context.CancellationToken))
        {
            if (!await reader.ReadAsync(context.CancellationToken))
            {
                return new CapacityReply
                {
                    Success = false,
                    Message = "Khong tim thay hoc phan"
                };
            }

            capacity = reader.GetInt32(0);
            registered = reader.GetInt32(1);
        }

        // Kiem tra yeu cau da duoc xu ly hay chua
        await using var checkCommand = new NpgsqlCommand(
            """
            SELECT course_id, action, available_seats
            FROM capacity_operations
            WHERE operation_id = @operationId
            """,
            connection,
            transaction);

        checkCommand.Parameters.AddWithValue(
            "operationId", request.OperationId);

        await using (var reader = await checkCommand.ExecuteReaderAsync(
            context.CancellationToken))
        {
            if (await reader.ReadAsync(context.CancellationToken))
            {
                int oldCourseId = reader.GetInt32(0);
                string oldAction = reader.GetString(1);
                int oldAvailable = reader.GetInt32(2);

                if (oldCourseId != request.CourseId ||
                    oldAction != action)
                {
                    return new CapacityReply
                    {
                        Success = false,
                        Message = "Ma thao tac da duoc su dung"
                    };
                }

                return new CapacityReply
                {
                    Success = true,
                    Message = "Yeu cau da duoc xu ly truoc do",
                    AvailableSeats = oldAvailable
                };
            }
        }

        // Kiem tra gioi han suc chua
        if (action == "Reserve" && registered >= capacity)
        {
            return new CapacityReply
            {
                Success = false,
                Message = "Lop hoc phan da day",
                AvailableSeats = 0
            };
        }

        if (action == "Release" && registered <= 0)
        {
            return new CapacityReply
            {
                Success = false,
                Message = "Khong co cho de tra",
                AvailableSeats = capacity
            };
        }

        int newRegistered = action == "Reserve"
            ? registered + 1
            : registered - 1;

        int availableSeats = capacity - newRegistered;

        // Cap nhat so cho
        await using var updateCommand = new NpgsqlCommand(
            """
            UPDATE courses
            SET "RegisteredCount" = @registered
            WHERE "Id" = @courseId
            """,
            connection,
            transaction);

        updateCommand.Parameters.AddWithValue(
            "registered", newRegistered);

        updateCommand.Parameters.AddWithValue(
            "courseId", request.CourseId);

        await updateCommand.ExecuteNonQueryAsync(
            context.CancellationToken);

        // Luu ma thao tac de tranh xu ly lap lai
        await using var insertCommand = new NpgsqlCommand(
            """
            INSERT INTO capacity_operations
                (operation_id, course_id, action, available_seats)
            VALUES
                (@operationId, @courseId, @action, @available)
            """,
            connection,
            transaction);

        insertCommand.Parameters.AddWithValue(
            "operationId", request.OperationId);

        insertCommand.Parameters.AddWithValue(
            "courseId", request.CourseId);

        insertCommand.Parameters.AddWithValue(
            "action", action);

        insertCommand.Parameters.AddWithValue(
            "available", availableSeats);

        await insertCommand.ExecuteNonQueryAsync(
            context.CancellationToken);

        await transaction.CommitAsync(context.CancellationToken);

        return new CapacityReply
        {
            Success = true,
            Message = action == "Reserve"
                ? "Giu cho thanh cong"
                : "Tra cho thanh cong",
            AvailableSeats = availableSeats
        };
    }
}
