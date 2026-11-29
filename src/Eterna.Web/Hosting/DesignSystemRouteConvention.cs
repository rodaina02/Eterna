using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace Eterna.Web.Hosting;

public sealed class DesignSystemRouteConvention : IPageRouteModelConvention
{
    public void Apply(PageRouteModel model)
    {
        if (!string.Equals(model.ViewEnginePath, "/DesignSystem", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        model.Selectors.Clear();
    }
}
