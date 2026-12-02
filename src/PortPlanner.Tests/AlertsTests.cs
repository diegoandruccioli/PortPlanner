using JsonSerializer = System.Text.Json.JsonSerializer;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Tests
{
    public class AlertsTests
    {
        [Theory]
        [InlineData("L'apostrofo e \"le virgolette\"")]
        [InlineData("Una \\ barra e una nuova\nriga")]
        [InlineData("È già pronto · 日本語")]
        [InlineData("<test> > &")]
        [InlineData("</script>")]
        public void Il_toast_rende_il_testo_letterale_con_un_valore_json_sicuro(string messaggio)
        {
            var controller = new ControllerDiProva();
            Alerts.AddError(controller, messaggio, 6000);
            var pagina = new PaginaDiProva { ViewContext = new ViewContext { ViewData = controller.ViewData } };

            var script = pagina.RenderAlertsWithToastify().Value;
            var valore = Regex.Match(script, """escapeMarkup:true,text:("(?:\\.|[^"\\])*"),duration:6000""");
            Assert.True(valore.Success);
            Assert.Equal(messaggio, JsonSerializer.Deserialize<string>(valore.Groups[1].Value));
            Assert.DoesNotContain("<", script);
            Assert.DoesNotContain(">", script);
            Assert.DoesNotContain("&", script);
        }

        private sealed class ControllerDiProva : Controller { }

        private sealed class PaginaDiProva : RazorPage<object>
        {
            public override Task ExecuteAsync() => Task.CompletedTask;
        }
    }
}
