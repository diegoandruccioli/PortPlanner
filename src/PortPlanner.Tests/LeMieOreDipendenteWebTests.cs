using System.Net;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Validazione;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Infrastructure;

namespace PortPlanner.Tests
{
    // Verifica dal web la pagina «Le mie ore» e i collegamenti alle notifiche di correzione.
    public class LeMieOreDipendenteWebTests : AppWebDiTest
    {
        private const string DipendenteAContratto = "sara.fontana@portplanner.it";
        private const string DipendenteAChiamata = "luigi.marini@portplanner.it";

        private async Task<string> Pagina(HttpClient client, string percorso)
        {
            using var risposta = await client.GetAsync(percorso);
            Assert.Equal(HttpStatusCode.OK, risposta.StatusCode);
            return WebUtility.HtmlDecode(await risposta.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task Ore_RispondeAlDipendenteEMostraMonteOre()
        {
            using var client = await Collegato(DipendenteAContratto);
            var dipendente = await Db.Dipendenti.SingleAsync(d => d.Utente.Email == DipendenteAContratto);

            var html = await Pagina(client, "/Dipendente/Ore");

            Assert.Contains($"di {dipendente.OreSettimanali} h", html);
        }

        [Fact]
        public async Task Ore_CambiaPeriodo()
        {
            using var client = await Collegato(DipendenteAContratto);
            var periodi = new[]
            {
                ("settimana", "Settimana"),
                ("mese", "Mese"),
                ("anno", "Anno")
            };

            foreach (var (periodo, etichetta) in periodi)
            {
                var html = await Pagina(client, $"/Dipendente/Ore?periodo={periodo}");
                var titoloTurni = periodo switch
                {
                    "settimana" => "Turni della settimana",
                    "mese" => "Turni del mese",
                    _ => "Turni dell'anno"
                };

                Assert.Contains($"?periodo={periodo}", html);
                Assert.Matches($"<a[^>]*aria-current=\"page\"[^>]*>{etichetta}</a>", html);
                Assert.Contains(titoloTurni, html);
            }
        }

        [Fact]
        public async Task Ore_MostraStraordinariAnnui()
        {
            var dipendente = await Db.Dipendenti.SingleAsync(d => d.Utente.Email == DipendenteAContratto);
            var anno = Orologio.Oggi.Year;
            var turni = await Db.AssegnazioniPersone
                .Include(p => p.AssegnazioneTeam)
                .Where(p => p.DipendenteId == dipendente.Id && p.AssegnazioneTeam.Data.Year == anno)
                .ToListAsync();
            Db.AssegnazioniPersone.RemoveRange(turni);
            dipendente.StraordinariPregressi = 60;
            dipendente.AnnoStraordinariPregressi = anno;
            await Db.SaveChangesAsync();

            using var client = await Collegato(DipendenteAContratto);
            var html = await Pagina(client, "/Dipendente/Ore?periodo=anno");

            Assert.Contains("60 di 300 h", html);
        }

        [Fact]
        public async Task Ore_AChiamataMostraOreEGiornateSenzaQuota()
        {
            var dipendente = await Db.Dipendenti.SingleAsync(d => d.Utente.Email == DipendenteAChiamata);
            var oggi = Orologio.Oggi;
            var inizioSettimana = oggi.InizioSettimana();
            var fineSettimana = inizioSettimana.AddDays(6);
            var inizioMese = new DateOnly(oggi.Year, oggi.Month, 1);
            var fineMese = new DateOnly(oggi.Year, oggi.Month, DateTime.DaysInMonth(oggi.Year, oggi.Month));
            var istante = Orologio.Adesso;
            var ore = await ServiziDiTest.Validazione(Db).Query(new RiepilogoOreQuery
            {
                DipendenteId = dipendente.Id,
                Data = oggi,
                Istante = istante,
                IncludiSettimaneDelMese = true
            });
            var turniSettimana = await ServiziDiTest.Turni(Db).Query(
                new TurniRiepilogoOreQuery
                {
                    DipendenteId = dipendente.Id,
                    Dal = inizioSettimana,
                    Al = fineSettimana,
                    Istante = istante
                });
            var turniMese = await ServiziDiTest.Turni(Db).Query(
                new TurniRiepilogoOreQuery
                {
                    DipendenteId = dipendente.Id,
                    Dal = inizioMese,
                    Al = fineMese,
                    Istante = istante
                });
            var giornateSettimana = turniSettimana
                .Where(t => t.Stato != StatoTurnoRiepilogo.NonSvolto).Select(t => t.Data).Distinct().Count();
            var giornateMese = turniMese
                .Where(t => t.Stato != StatoTurnoRiepilogo.NonSvolto).Select(t => t.Data).Distinct().Count();

            using var client = await Collegato(DipendenteAChiamata);
            var html = await Pagina(client, "/Dipendente/Ore?periodo=settimana");

            Assert.Contains($"{ore.OreSettimana} h", html);
            Assert.Contains($"{giornateSettimana} giornate", html);
            Assert.Contains($"{ore.OreMese} h", html);
            Assert.Contains($"{giornateMese} giornate", html);
            Assert.DoesNotContain("<dt>Monte ore</dt>", html);
            Assert.DoesNotContain("Straordinari annuali", html);
            Assert.DoesNotContain("Straordinari della settimana", html);
        }

        [Fact]
        public async Task Ore_NonSvoltoMostraZeroBadgeENota()
        {
            var dipendente = await Db.Dipendenti.SingleAsync(d => d.Utente.Email == DipendenteAContratto);
            var dataTurno = Orologio.Oggi.AddYears(-1);
            var barca = new Barca
            {
                Nome = "Barca turno non svolto",
                SitoId = await Db.Siti.Select(s => s.Id).FirstAsync(),
                Arrivo = dataTurno,
                Partenza = dataTurno
            };
            var teamId = await Db.Team.Select(t => t.Id).FirstAsync();
            Db.Barche.Add(barca);
            Db.AssegnazioniTeam.Add(new AssegnazioneTeam
            {
                Barca = barca,
                Data = dataTurno,
                Slot = Slot.Dalle6Alle12,
                TeamId = teamId,
                Origine = OrigineAssegnazione.Supervisore,
                Persone =
                {
                    new AssegnazionePersona
                    {
                        DipendenteId = dipendente.Id,
                        Ruolo = dipendente.RuoloPrincipale,
                        NonSvolto = true
                    }
                }
            });
            await Db.SaveChangesAsync();

            using var client = await Collegato(DipendenteAContratto);
            var html = await Pagina(client,
                $"/Dipendente/Ore?periodo=mese&data={dataTurno.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");

            Assert.Contains("0 h", html);
            Assert.Contains("text-bg-light", html);
            Assert.Contains("Non svolto", html);
            Assert.Contains(barca.Nome, html);
            Assert.Contains("Il turno di", html);
            Assert.Contains("è stato segnato come non svolto dal supervisore", html);
        }

        [Fact]
        public async Task Ore_FiltraDipendenteDaCookie()
        {
            var altro = await Db.Dipendenti.SingleAsync(d => d.Utente.Email == DipendenteAChiamata);
            var inizioSettimana = Orologio.Oggi.InizioSettimana();
            var barca = new Barca
            {
                Nome = "Barca solo altro dipendente",
                SitoId = await Db.Siti.Select(s => s.Id).FirstAsync(),
                Arrivo = inizioSettimana,
                Partenza = inizioSettimana.AddDays(6)
            };
            var teamId = await Db.Team.Select(t => t.Id).FirstAsync();
            Db.Barche.Add(barca);
            Db.AssegnazioniTeam.Add(new AssegnazioneTeam
            {
                Barca = barca,
                Data = inizioSettimana,
                Slot = Slot.Dalle6Alle12,
                TeamId = teamId,
                Origine = OrigineAssegnazione.Supervisore,
                Persone = { new AssegnazionePersona { DipendenteId = altro.Id, Ruolo = altro.RuoloPrincipale } }
            });
            await Db.SaveChangesAsync();

            using var client = await Collegato(DipendenteAContratto);
            var html = await Pagina(client, "/Dipendente/Ore?periodo=settimana");

            Assert.DoesNotContain(barca.Nome, html);
        }

        [Fact]
        public async Task Profilo_CollegaLeMieOre()
        {
            using var client = await Collegato(DipendenteAContratto);

            var html = await Pagina(client, "/Dipendente/Profilo");

            Assert.Contains("href=\"/Dipendente/Ore\"", html);
            Assert.Contains("Vedi le mie ore", html);
        }

        [Fact]
        public void CorrezioneOre_CreaLinkOre()
        {
            var dipendenteId = Guid.NewGuid();

            var notifica = NotificheService.PreparaCorrezioneOre(
                dipendenteId, Orologio.Oggi, Slot.Dalle6Alle12, "Barca A", "Sito 1", true, Orologio.Adesso);

            Assert.Equal("/Dipendente/Ore", notifica.Link);
        }

        [Fact]
        public async Task CorrezioneOre_ClickLinkStoricoVaAlleOre()
        {
            var dipendente = await Db.Dipendenti.SingleAsync(d => d.Utente.Email == DipendenteAContratto);
            var notifica = new Notifica
            {
                Id = Guid.NewGuid(),
                DipendenteId = dipendente.Id,
                Tipo = TipoNotifica.CorrezioneOre,
                Titolo = "Correzione delle tue ore",
                Dettaglio = "Correzione di prova.",
                Link = "/Dipendente/Profilo",
                Letto = true,
                Data = Orologio.Adesso
            };
            Db.Notifiche.Add(notifica);
            await Db.SaveChangesAsync();

            using var client = await Collegato(DipendenteAContratto);
            using var risposta = await client.PostAsync("/Dipendente/Notifiche/Apri",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["id"] = notifica.Id.ToString() }));

            Assert.Equal(HttpStatusCode.Redirect, risposta.StatusCode);
            Assert.Equal("/Dipendente/Ore", risposta.Headers.Location?.OriginalString);
        }
    }
}
