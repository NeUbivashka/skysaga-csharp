namespace SkySaga.Data.Entities;

public class KnownResource
{
    public long NameHash { get; set; }
    public List<long> Materials { get; set; } = [];
}
