
namespace Registration.Api.Models;

public class Student
{
    public int Id { get; set; }
    public string StudentCode { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public List<Registration> Registrations { get; set; } = new();
}
