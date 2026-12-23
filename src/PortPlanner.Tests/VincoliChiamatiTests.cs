using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Validazione;
using PortPlanner.Web;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Disponibilita;

namespace PortPlanner.Tests
{
    // Il modal «Vincoli contrattuali» di chi è a chiamata: tre righe, ciascuna nei limiti o con avviso.
    public class VincoliChiamatiTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly DateTimeOffset IstanteDiProva = new(2026, 11, 16, 0, 0, 0, TimeSpan.Zero);

        private static Guid IdDi(PortPlannerDbContext contesto, string cognome) =>
            contesto.Dipendenti.Single(d => d.Utente.Cognome == cognome).Id;

        private static async Task<RiepilogoVincoliDTO> Riepilogo(PortPlannerDbContext contesto, string cognome) =>
            await ServiziDiTest.Validazione(contesto).Query(
                new RiepilogoVincoliQuery { DipendenteId = IdDi(contesto, cognome), Data = Oggi, Istante = IstanteDiProva });

        // Aggiunge un turno di Luigi Marini nello stesso team e sulla stessa barca di uno dei suoi turni del seed.
        private static async Task AggiungiTurno(PortPlannerDbContext contesto, DateOnly data, Slot slot)
        {
            var luigi = IdDi(contesto, "Marini");
            var modello = contesto.AssegnazioniPersone.Include(p => p.AssegnazioneTeam)
                .First(p => p.DipendenteId == luigi).AssegnazioneTeam;
            var turno = new AssegnazioneTeam
            {
                BarcaId = modello.BarcaId, TeamId = modello.TeamId, Data = data, Slot = slot,
                Origine = OrigineAssegnazione.Supervisore
            };
            turno.Persone.Add(new AssegnazionePersona { DipendenteId = luigi, Ruolo = Ruolo.Operaio });
            contesto.AssegnazioniTeam.Add(turno);
            await contesto.SaveChangesAsync();
        }

        private static async Task Disponibile(PortPlannerDbContext contesto, DateOnly giorno, bool disponibile)
        {
            var luigi = IdDi(contesto, "Marini");
            var riga = contesto.DisponibilitaGiorni.SingleOrDefault(d => d.DipendenteId == luigi && d.Data == giorno);
            if (riga == null)
                contesto.DisponibilitaGiorni.Add(new DisponibilitaGiorno { DipendenteId = luigi, Data = giorno, Disponibile = disponibile });
            else
                riga.Disponibile = disponibile;
            await contesto.SaveChangesAsync();
        }

        [Fact]
        public async Task Un_chiamato_senza_avvisi_ha_tre_righe_nei_limiti()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var risposta = await Riepilogo(contesto, "Marini");

            Assert.Equal(
                new[] { TipoAvviso.UnTurnoAlGiorno, TipoAvviso.RiposoGiornaliero, TipoAvviso.DisponibilitaNonDichiarata },
                risposta.Righe.Select(r => r.Tipo));
            Assert.All(risposta.Righe, r =>
            {
                Assert.Equal(StatoVincolo.NeiLimiti, r.Stato);
                Assert.Equal("Nei limiti", r.Valore);
            });
            Assert.Equal(0, risposta.RigheConAvviso);
            Assert.True(risposta.AChiamata);
        }

        [Fact]
        public async Task Due_turni_nello_stesso_giorno_danno_un_solo_avviso_sulla_riga_un_turno_al_giorno()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var giorno = Oggi.AddDays(1);
            await Disponibile(contesto, giorno, true);
            await AggiungiTurno(contesto, giorno, Slot.Dalle6Alle12);
            await AggiungiTurno(contesto, giorno, Slot.Dalle12Alle18);

            var risposta = await Riepilogo(contesto, "Marini");
            var riga = risposta.Righe.Single(r => r.Tipo == TipoAvviso.UnTurnoAlGiorno);

            Assert.Equal(StatoVincolo.ConAvviso, riga.Stato);
            Assert.Equal("1 avviso", riga.Valore);
            Assert.Equal("Mer 18 · 6–12 e 12–18: due turni nello stesso giorno.", riga.Dettaglio);
            Assert.Equal(StatoVincolo.NeiLimiti, risposta.Righe.Single(r => r.Tipo == TipoAvviso.DisponibilitaNonDichiarata).Stato);
            Assert.Equal(1, risposta.RigheConAvviso);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Un_turno_in_un_giorno_senza_disponibilita_accesa_ha_l_avviso_sulla_disponibilita(bool rigaSpenta)
        {
            using var contesto = ContestoDiTest.ConSeed();
            var giorno = Oggi.AddDays(2);
            if (rigaSpenta)
                await Disponibile(contesto, giorno, false);
            await AggiungiTurno(contesto, giorno, Slot.Dalle12Alle18);

            var risposta = await Riepilogo(contesto, "Marini");
            var riga = risposta.Righe.Single(r => r.Tipo == TipoAvviso.DisponibilitaNonDichiarata);

            Assert.Equal(StatoVincolo.ConAvviso, riga.Stato);
            Assert.Equal("1 avviso", riga.Valore);
            Assert.Equal("Non dichiarata per Gio 19.", riga.Dettaglio);
            Assert.Equal(StatoVincolo.NeiLimiti, risposta.Righe.Single(r => r.Tipo == TipoAvviso.UnTurnoAlGiorno).Stato);
            Assert.Equal(1, risposta.RigheConAvviso);
        }

        [Fact]
        public async Task Il_preavviso_breve_non_e_una_riga_del_modal()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var risposta = await Riepilogo(contesto, "Marini");

            Assert.DoesNotContain(risposta.Righe, r => r.Tipo == TipoAvviso.PreavvisoBreve);
        }

        [Fact]
        public async Task Chi_e_a_contratto_ha_ancora_le_sue_sei_righe()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var risposta = await Riepilogo(contesto, "Neri");

            Assert.Equal(6, risposta.Righe.Count);
            Assert.False(risposta.AChiamata);
            Assert.DoesNotContain(risposta.Righe, r => r.Tipo is TipoAvviso.UnTurnoAlGiorno or TipoAvviso.DisponibilitaNonDichiarata);
        }

        [Fact]
        public async Task La_pagina_del_lavoratore_mostra_il_conteggio_nel_link_e_le_tre_righe()
        {
            using var fabbrica = new WebApplicationFactory<Program>();
            using var app = fabbrica.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                var opzioni = ContestoDiTest.Opzioni();
                services.RemoveAll<DbContextOptions<PortPlannerDbContext>>();
                services.AddSingleton(opzioni);
            }));
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PortPlannerDbContext>();
            var oggi = Orologio.Oggi;
            await AggiungiTurno(db, oggi, Slot.Dalle0Alle6);
            await AggiungiTurno(db, oggi, Slot.Dalle6Alle12);
            var atteso = (await ServiziDiTest.Validazione(db).Query(new RiepilogoVincoliQuery
            {
                DipendenteId = IdDi(db, "Marini"), Data = oggi, Istante = DateTimeOffset.UtcNow
            })).RigheConAvviso;
            Assert.True(atteso >= 1);

            using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            using var login = await client.PostAsync("/Login/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = "mario.rossi@portplanner.it", ["Password"] = DataGenerator.PasswordDiProva
            }));
            Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

            var html = WebUtility.HtmlDecode(await client.GetStringAsync($"/Supervisore/Utenti/Dettaglio?id={IdDi(db, "Marini")}"));

            Assert.Contains($"{atteso} {(atteso == 1 ? "avviso" : "avvisi")} · Vincoli contrattuali", html);
            Assert.Contains("Un turno al giorno", html);
            Assert.Contains("Riposo giornaliero", html);
            Assert.Contains("Disponibilità rispettata", html);
            Assert.Contains("Gli avvisi non bloccano le assegnazioni. Il lavoratore non li vede.", html);
        }
    }
}
