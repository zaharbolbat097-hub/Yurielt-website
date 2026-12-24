using Yurielt.Web.Data;

namespace Yurielt.Web.Services;

public sealed class SearchFilters
{
    public string Mode { get; set; } = "all";
    public int? Place { get; set; }
    public PropertyKind? Kind { get; set; }
    public int? Min { get; set; }
    public int? Max { get; set; }
    public int? Rooms { get; set; }
    public int? MinArea { get; set; }
    public int? MaxArea { get; set; }
    public bool InvalidPrice => Min > Max;
    public bool InvalidArea => MinArea > MaxArea;
    public string Sort { get; set; } = "new";
    public bool Compact { get; set; }
    public IReadOnlyList<Settlement> Places { get; set; } = [];
}
