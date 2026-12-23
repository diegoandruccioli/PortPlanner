using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Richieste;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Tests
{
    public class PreavvisoDipendenteWebTests : AppWebDiTest
    {
        private const string Sara = "sara.fontana@portplanner.it";
        private const string Luigi = "luigi.marini@portplanner.it";
        private const string Badge = "data-preavviso-fino=\"";

        private async Task<AssegnazionePersona> Turno(string email, DateOnly giorno, Slot slot, int? anticipo)
        {
            var id = await Db.Dipendenti.Where(d => d.Utente.Email == email).Select(d => d.Id).SingleAsync();
            var barca = await Db.Barche.Include(b => b.Sito).SingleAsync(b => b.Nome == "Barca B");
            var turno = await Db.AssegnazioniTeam.SingleOrDefaultAsync(a =>
                a.Data == giorno && a.Slot == slot && a.BarcaId == barca.Id)
                ?? new AssegnazioneTeam { Barca = barca, Data = giorno, Slot = slot, TeamId = Db.Team.First().Id };
            var persona = new AssegnazionePersona
            {
                DipendenteId = id, AssegnazioneTeam = turno, Ruolo = Ruolo.Operaio,
                AssegnatoIl = anticipo.HasValue ? RichiesteTempo.InizioSlot(giorno, slot).AddHours(-anticipo.Value) : null
            };
            Db.AssegnazioniPersone.Add(persona);
            await Db.SaveChangesAsync();
            return persona;
        }

        private static Notifica Ingresso(AssegnazionePersona persona, string altroTeam = null)
        {
            var turno = persona.AssegnazioneTeam;
            return NotificheService.PreparaNuovoTurno(persona.DipendenteId, turno.BarcaId, turno.Data, turno.Slot,
                turno.Barca.Nome, turno.Barca.Sito.Nome, persona.AssegnatoIl.Value, altroTeam);
        }

        [Theory]
        [InlineData(Sara)]
        [InlineData(Luigi)]
        public async Task Oggi_e_prossimi_turni_mostrano_il_badge_solo_sulle_righe_interessate(string email)
        {
            using var client = await Collegato(email);
            var oggi = Orologio.Oggi;
            await Turno(email, oggi, Slot.Dalle18Alle24, 1);
            await Turno(email, oggi.AddDays(1), Slot.Dalle0Alle6, 12);
            await Turno(email, oggi.AddDays(1), Slot.Dalle18Alle24, 24);

            var html = await client.GetStringAsync("/Dipendente/Turni");
            var righe = Regex.Matches(html, "<article .*?</article>", RegexOptions.Singleline)
                .Select(m => m.Value).Where(r => r.Contains("Barca B")).ToList();
            Assert.Contains(Badge, righe[0]);
            Assert.Contains(Badge, righe[1]);
            Assert.DoesNotContain(Badge, righe[2]);
            Assert.Contains("fa-triangle-exclamation", righe[0]);
            Assert.Contains("Preavviso breve", righe[1]);
        }

        [Theory]
        [InlineData(null)]
        [InlineData(25)]
        [InlineData(24)]
        public async Task Senza_data_o_con_preavviso_sufficiente_non_appare_il_badge(int? anticipo)
        {
            using var client = await Collegato(Luigi);
            await Turno(Luigi, Orologio.Oggi, Slot.Dalle18Alle24, anticipo);
            using var richiesta = new HttpRequestMessage(HttpMethod.Get, "/Dipendente/Turni");
            richiesta.Headers.Add("X-Requested-With", "XMLHttpRequest");
            var html = await (await client.SendAsync(richiesta)).Content.ReadAsStringAsync();
            Assert.Contains("Barca B", html);
            Assert.DoesNotContain(Badge, html);
            Assert.DoesNotContain("campanella", html);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("Team 4")]
        public async Task Il_badge_della_notifica_segue_la_sola_assegnazione_originale(string altroTeam)
        {
            using var client = await Collegato(Luigi);
            var persona = await Turno(Luigi, Orologio.Oggi, Slot.Dalle18Alle24, 1);
            var notifica = Ingresso(persona, altroTeam);
            var testo = notifica.Dettaglio;
            Db.Notifiche.Add(notifica);
            await Db.SaveChangesAsync();

            var elenco = await client.GetStringAsync("/Dipendente/Notifiche/Elenco?filtro=non-letti");
            Assert.Contains(notifica.Titolo, elenco);
            Assert.Single(Regex.Matches(elenco, Badge));
            Assert.Single(Regex.Matches(elenco, "Preavviso breve"));
            Assert.Contains("Non letti (1)", elenco);
            Assert.False((await Db.Notifiche.AsNoTracking().SingleAsync(n => n.Id == notifica.Id)).Letto);
            Assert.StartsWith(NotificheService.DescrizioneTurno(Orologio.Oggi, Slot.Dalle18Alle24, "Barca B", persona.AssegnazioneTeam.Barca.Sito.Nome), testo);
            Assert.EndsWith(" · Preavviso breve", testo);

            using var altro = await Collegato(Sara);
            Assert.DoesNotContain(notifica.Id.ToString(), await altro.GetStringAsync("/Dipendente/Notifiche"));
            notifica.Letto = true;
            await Db.SaveChangesAsync();
            Assert.DoesNotContain(Badge, await client.GetStringAsync("/Dipendente/Notifiche?filtro=non-letti"));
            Assert.Contains(Badge, await client.GetStringAsync("/Dipendente/Notifiche?filtro=tutte"));

            persona.AssegnatoIl = persona.AssegnatoIl.Value.AddMinutes(1);
            await Db.SaveChangesAsync();
            Assert.DoesNotContain(Badge, await client.GetStringAsync("/Dipendente/Notifiche"));
            Db.AssegnazioniPersone.Remove(persona);
            await Db.SaveChangesAsync();
            Assert.DoesNotContain(Badge, await client.GetStringAsync("/Dipendente/Notifiche"));
            Assert.Equal(testo, (await Db.Notifiche.AsNoTracking().SingleAsync(n => n.Id == notifica.Id)).Dettaglio);
        }

        [Fact]
        public async Task Testo_uguale_o_tipo_diverso_non_bastano_per_accendere_il_badge()
        {
            using var client = await Collegato(Luigi);
            var persona = await Turno(Luigi, Orologio.Oggi, Slot.Dalle18Alle24, 2);
            var altraBarca = Ingresso(persona);
            altraBarca.BarcaTurnoId = Guid.NewGuid();
            var storica = Ingresso(persona);
            storica.GiornoTurno = null;
            var tolto = Ingresso(persona);
            tolto.Tipo = TipoNotifica.TurnoRimosso;
            var ore = Ingresso(persona);
            ore.Tipo = TipoNotifica.CorrezioneOre;
            var ripristino = NotificheService.PreparaTurnoRipristinato(persona.DipendenteId, Orologio.Oggi,
                Slot.Dalle18Alle24, "Barca B", "Sito 2", persona.AssegnatoIl.Value);
            var passato = await Turno(Luigi, Orologio.Oggi.AddDays(-1), Slot.Dalle18Alle24, 1);
            var ordinario = await Turno(Luigi, Orologio.Oggi.AddDays(1), Slot.Dalle0Alle6, 24);
            Db.Notifiche.AddRange(altraBarca, storica, tolto, ore, ripristino, Ingresso(passato), Ingresso(ordinario));
            await Db.SaveChangesAsync();

            var html = await client.GetStringAsync("/Dipendente/Notifiche");
            Assert.Contains("Tutte (7)", html);
            Assert.Contains("ripristinato dopo annullamento", html);
            Assert.DoesNotContain(Badge, html);
        }
    }
}
