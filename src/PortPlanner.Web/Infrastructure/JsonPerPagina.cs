using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace PortPlanner.Web.Infrastructure
{
    // I dati iniziali dei componenti Vue. Il JSON finisce dentro un tag script:
    // i caratteri dell'HTML vanno scritti come codici.
    public static class JsonPerPagina
    {
        public static string Serializza(object modello) => JsonConvert.SerializeObject(modello, new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            StringEscapeHandling = StringEscapeHandling.EscapeHtml
        });
    }
}
