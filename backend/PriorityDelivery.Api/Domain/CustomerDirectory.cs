using NetTopologySuite.Geometries;
namespace PriorityDelivery.Api.Domain;

public enum ContactRole { Sender, Recipient, Billing, Other }
public class CustomerContact : Entity
{
    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;
    public ContactRole Role { get; set; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? Email { get; set; }
    public string Notes { get; set; } = "";
    public bool Active { get; set; } = true;
}
public class CustomerAddress : Entity
{
    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;
    public string Label { get; set; } = "";
    public string Address { get; set; } = "";
    public Point Location { get; set; } = null!;
    public string Instructions { get; set; } = "";
    public bool Active { get; set; } = true;
}
