namespace FlowOS.Web.Components.Shared;

public interface IIconRegistry
{
    bool TryGet(string name, out SolarIcon icon);
}
