
namespace Registration.Api.Models;

public class Course
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int Capacity { get; set; }
    public int RegisteredCount { get; set; }
    public List<Registration> Registrations { get; set; } = new();
}
