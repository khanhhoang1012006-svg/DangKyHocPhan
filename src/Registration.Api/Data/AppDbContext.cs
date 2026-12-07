
using Microsoft.EntityFrameworkCore;
using StudentModel = global::Registration.Api.Models.Student;
using CourseModel = global::Registration.Api.Models.Course;
using RegistrationModel = global::Registration.Api.Models.Registration;

namespace Registration.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<StudentModel> Students => Set<StudentModel>();

    public DbSet<CourseModel> Courses => Set<CourseModel>();

    public DbSet<RegistrationModel> Registrations
        => Set<RegistrationModel>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StudentModel>()
            .ToTable("students");

        modelBuilder.Entity<CourseModel>()
            .ToTable("courses");

        modelBuilder.Entity<RegistrationModel>()
            .ToTable("registrations");
    }
}
