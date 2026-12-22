using Microsoft.AspNetCore.Components;

namespace JetBrainsLicenseServer.Web.Components.Shared;

public sealed class CatalogCardContext<TItem>
    where TItem : class
{
    public CatalogCardContext(TItem item, EventCallback select)
    {
        ArgumentNullException.ThrowIfNull(item);

        Item = item;
        Select = select;
    }

    public TItem Item { get; }

    public EventCallback Select { get; }
}
