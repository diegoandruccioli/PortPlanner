using System.Security.Claims;
using JsonSerializer = System.Text.Json.JsonSerializer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Web.Areas;
using PortPlanner.Web.Areas.Supervisore.Assenze;
using PortPlanner.Web.Infrastructure;
using Capogruppo = PortPlanner.Web.Areas.Capogruppo;
using Dipendente = PortPlanner.Web.Areas.Dipendente;
using Supervisore = PortPlanner.Web.Areas.Supervisore;
using PortPlanner.Services.Assenze;

namespace PortPlanner.Tests
{
    /// <summary>
    /// Come i controller ricavano l'id dell'utente dal claim NameIdentifier. I casi con claim valido sono già
    /// coperti dai test web esistenti (GestioneBarcaWebTests, RichiesteR8WebTests, AssenzeDipendenteTests,
    /// AssenzeSupervisoreTests, RichiediDipendentiTests, TeamWebTests): qui ci sono il legame gettone-utente e i casi
    /// con claim mancante o non valido, che il cookie reale non produce.
    /// </summary>
    public class UtenteIdControllerTests
    {
        private const string UtenteNonRiconosciuto = "Utente non riconosciuto.";

        public static TheoryData<string> ClaimNonValidi => new() { null, "non-un-guid" };

        private static ControllerContext Contesto(string claim)
        {
            var claims = claim == null ? Array.Empty<Claim>() : new[] { new Claim(ClaimTypes.NameIdentifier, claim) };
            var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
            return new ControllerContext { HttpContext = http };
        }

        private static T Con<T>(T controller, string claim, IdentitaViewModel identita = null) where T : Controller
        {
            controller.ControllerContext = Contesto(claim);
            if (identita != null)
                controller.ViewData[IdentitaViewModel.VIEWDATA_IDENTITACORRENTE_KEY] = identita;
            return controller;
        }

        // ---------- Richieste: errore 400 «Utente non riconosciuto.» ----------

        [Theory]
        [MemberData(nameof(ClaimNonValidi))]
        public async Task Richieste_supervisore_accetta_senza_utente_valido_risponde_400(string claim)
        {
            var controller = Con(new Supervisore.RichiesteController(null), claim);

            var risposta = Assert.IsType<BadRequestObjectResult>(await controller.Accetta(Guid.NewGuid()));

            Assert.Contains(UtenteNonRiconosciuto, JsonSerializer.Serialize(risposta.Value));
        }

        [Theory]
        [MemberData(nameof(ClaimNonValidi))]
        public async Task Richieste_supervisore_annulla_senza_utente_valido_risponde_400(string claim)
        {
            var controller = Con(new Supervisore.RichiesteController(null), claim);

            var risposta = Assert.IsType<BadRequestObjectResult>(await controller.Annulla("gettone"));

            Assert.Contains(UtenteNonRiconosciuto, JsonSerializer.Serialize(risposta.Value));
        }

        [Theory]
        [MemberData(nameof(ClaimNonValidi))]
        public async Task Richieste_capogruppo_rifiuta_senza_utente_valido_risponde_400(string claim)
        {
            var controller = Con(new Capogruppo.RichiesteController(null), claim);

            var risposta = Assert.IsType<BadRequestObjectResult>(await controller.Rifiuta(Guid.NewGuid()));

            Assert.Contains(UtenteNonRiconosciuto, JsonSerializer.Serialize(risposta.Value));
        }

        // ---------- Gettoni di annullamento: legati all'id del claim ----------

        [Fact]
        public async Task GestioneBarca_supervisore_annulla_consuma_solo_il_gettone_dell_utente_del_claim()
        {
            var store = new AnnullaSlotStore();
            var utente = Guid.NewGuid();
            var altro = Guid.NewGuid();
            var gettone = store.Registra(utente, new object());

            var comAltro = Con(new Supervisore.GestioneBarcaController(null, store), altro.ToString());
            Assert.IsType<BadRequestObjectResult>(await comAltro.Annulla(gettone));
            // Un altro utente non l'ha consumato.
            Assert.NotNull(store.Prendi(gettone, utente));

            gettone = store.Registra(utente, new object());
            var comUtente = Con(new Supervisore.GestioneBarcaController(null, store), utente.ToString());
            Assert.IsType<BadRequestObjectResult>(await comUtente.Annulla(gettone));
            // Il comando non è un annullamento valido, ma è stato preso con l'id del claim.
            Assert.Null(store.Prendi(gettone, utente));
        }

        [Fact]
        public async Task GestioneBarca_capogruppo_annulla_consuma_solo_il_gettone_dell_utente_del_claim()
        {
            var store = new AnnullaSlotStore();
            var utente = Guid.NewGuid();
            var identita = new IdentitaViewModel { DipendenteId = Guid.NewGuid(), TeamId = Guid.NewGuid() };

            var gettone = store.Registra(utente, new object());
            var com = Con(new Capogruppo.GestioneBarcaController(null, store), Guid.NewGuid().ToString(), identita);
            Assert.IsType<BadRequestObjectResult>(await com.Annulla(gettone));
            Assert.NotNull(store.Prendi(gettone, utente));

            gettone = store.Registra(utente, new object());
            com = Con(new Capogruppo.GestioneBarcaController(null, store), utente.ToString(), identita);
            Assert.IsType<BadRequestObjectResult>(await com.Annulla(gettone));
            Assert.Null(store.Prendi(gettone, utente));
        }

        // ---------- Claim mancante o non Guid: OperazioneNonConsentitaException «Utente non riconosciuto.» ----------

        [Theory]
        [MemberData(nameof(ClaimNonValidi))]
        public async Task GestioneBarca_supervisore_annulla_senza_utente_valido_lancia(string claim)
        {
            var controller = Con(new Supervisore.GestioneBarcaController(null, new AnnullaSlotStore()), claim);

            var eccezione = await Record.ExceptionAsync(() => controller.Annulla("gettone"));

            var errore = Assert.IsType<OperazioneNonConsentitaException>(eccezione);
            Assert.Equal(UtenteNonRiconosciuto, errore.Message);
        }

        [Theory]
        [MemberData(nameof(ClaimNonValidi))]
        public async Task GestioneBarca_capogruppo_annulla_senza_utente_valido_lancia(string claim)
        {
            var identita = new IdentitaViewModel { DipendenteId = Guid.NewGuid(), TeamId = Guid.NewGuid() };
            var controller = Con(new Capogruppo.GestioneBarcaController(null, new AnnullaSlotStore()), claim, identita);

            var eccezione = await Record.ExceptionAsync(() => controller.Annulla("gettone"));

            var errore = Assert.IsType<OperazioneNonConsentitaException>(eccezione);
            Assert.Equal(UtenteNonRiconosciuto, errore.Message);
        }

        [Theory]
        [MemberData(nameof(ClaimNonValidi))]
        public async Task GestioneSlot_capogruppo_annulla_senza_utente_valido_lancia(string claim)
        {
            var identita = new IdentitaViewModel { DipendenteId = Guid.NewGuid(), TeamId = Guid.NewGuid() };
            var controller = Con(new Capogruppo.GestioneSlotController(null, new AnnullaSlotStore(), null), claim, identita);

            var eccezione = await Record.ExceptionAsync(() => controller.Annulla(new Capogruppo.RichiestaDiAnnullamento { Gettone = "x" }));

            var errore = Assert.IsType<OperazioneNonConsentitaException>(eccezione);
            Assert.Equal(UtenteNonRiconosciuto, errore.Message);
        }

        // Il catch di OperazioneNonConsentitaException in EseguiAssenza trasforma l'errore in 400.
        [Theory]
        [MemberData(nameof(ClaimNonValidi))]
        public async Task Assenze_supervisore_approva_senza_utente_valido_risponde_400(string claim)
        {
            var controller = Con(new Supervisore.AssenzeController(null), claim);

            var risposta = Assert.IsType<BadRequestObjectResult>(
                await controller.Approva(new ApprovaViewModel { AssenzaId = Guid.NewGuid() }));

            Assert.Contains(UtenteNonRiconosciuto, JsonSerializer.Serialize(risposta.Value));
        }

        // Il catch di OperazioneNonConsentitaException attorno all'invio ora intercetta l'errore: avviso e redirect al form.
        [Theory]
        [MemberData(nameof(ClaimNonValidi))]
        public async Task Assenze_dipendente_richiedi_senza_utente_valido_torna_al_form(string claim)
        {
            var identita = new IdentitaViewModel { NomeCompleto = "Mario Rossi", DipendenteId = Guid.NewGuid() };
            var controller = Con(new Dipendente.AssenzeController(null, null), claim, identita);
            controller.TempData = new TempDataDictionary(controller.HttpContext, new TempDataVuoti());
            var oggi = new DateOnly(2030, 1, 10);
            var model = new Dipendente.Assenze.RichiediAssenzaViewModel { Tipo = TipoAssenza.Ferie, Dal = oggi, Al = oggi };

            var redirect = Assert.IsType<RedirectToRouteResult>(await controller.Richiedi(model));

            Assert.Equal("Richiedi", redirect.RouteValues["action"]);
            Assert.Equal("Assenze", redirect.RouteValues["controller"]);
            Assert.Equal("Dipendente", redirect.RouteValues["area"]);
        }

        // ---------- TeamController: niente più Guid.Empty, errore come negli altri controller ----------

        [Theory]
        [MemberData(nameof(ClaimNonValidi))]
        public async Task Team_index_senza_utente_valido_lancia(string claim)
        {
            using var db = new PortPlannerDbContext(ContestoDiTest.Opzioni());
            var controller = Con(new Supervisore.TeamController(ServiziDiTest.Team(db), new TeamUndoStore(),
                NullLogger<Supervisore.TeamController>.Instance), claim);
            controller.TempData = new TempDataDictionary(controller.HttpContext, new TempDataVuoti());

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => controller.Index((Guid?)null));

            Assert.Equal(UtenteNonRiconosciuto, errore.Message);
        }

        private sealed class TempDataVuoti : ITempDataProvider
        {
            public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
            public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
        }
    }
}
