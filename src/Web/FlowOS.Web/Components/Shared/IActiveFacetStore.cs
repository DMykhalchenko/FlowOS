namespace FlowOS.Web.Components.Shared;

public interface IActiveFacetStore
{
    string ActiveFacet { get; }
    event Action? Changed;
    void Initialize(IReadOnlyList<string> availableRoles, string? preferred = null);
    void SetFacet(string facet);
}

public sealed class DefaultActiveFacetStore : IActiveFacetStore
{
    private string _active = string.Empty;

    public string ActiveFacet => _active;
    public event Action? Changed;

    public void Initialize(IReadOnlyList<string> availableRoles, string? preferred = null)
    {
        if (preferred is not null && availableRoles.Contains(preferred))
            _active = preferred;
        else if (availableRoles.Count > 0)
            _active = availableRoles[0];
    }

    public void SetFacet(string facet)
    {
        _active = facet;
        Changed?.Invoke();
    }
}
