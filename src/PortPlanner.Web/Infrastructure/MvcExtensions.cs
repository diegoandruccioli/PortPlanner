using System.Globalization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc.Razor;

namespace PortPlanner.Web.Infrastructure
{
    public static class MvcExtensions
    {
        public static CultureInfo CurrentCulture(this RazorPage page)
        {
            var rqf = page.Context.Features.Get<IRequestCultureFeature>();
            return rqf.RequestCulture.Culture;
        }
    }
}