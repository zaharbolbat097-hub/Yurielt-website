using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace Yurielt.Web.Services;

public static class EditorialImages
{
    // The built-in image tag helper versions src only. Version each srcset candidate too.
    public static string Editorial(this IUrlHelper url, string name)
    {
        var http = url.ActionContext.HttpContext;
        var versions = http.RequestServices.GetRequiredService<IFileVersionProvider>();
        var path = url.Content($"~/images/editorial/{name}")!;
        return versions.AddFileVersionToPath(http.Request.PathBase, path);
    }
}
