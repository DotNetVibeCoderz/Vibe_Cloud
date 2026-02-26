using System.ComponentModel.DataAnnotations;

namespace IDCHExplorer.Data;

public class CloudAccount
{
    [Key]
    public int Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public string ApiKey { get; set; } = string.Empty;
}
