using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Tests
{
    // I comandi della 2.0 e le richieste: quando un turno viene tolto o rimesso.
    public class RichiesteSlotTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;

        private readonly DbContextOptions<PortPlannerDbContext> _opzioni =
            ContestoDiTest.Opzioni();

        public RichiesteSlotTests()
        {
            using var contesto = ContestoDiTest.ConSeed(_opzioni, Oggi);
        }

        private static PianificazioneService Servizio(PortPlannerDbContext contesto) =>
            new(contesto, new ValidazioneService(contesto), new RichiesteService(contesto),
                new AssenzeService(contesto), new AvvisiService(contesto));

        // Ogni comando ha il suo contesto, come una richiesta web.
        private async Task<EsitoSlotDTO> Esegui(Func<PianificazioneService, Task<EsitoSlotDTO>> comando)
        {
            using var contesto = ContestoDiTest.Apri(_opzioni);
            return await comando(Servizio(contesto));
        }

        private T Leggi<T>(Func<PortPlannerDbContext, T> query)
        {
            using var contesto = ContestoDiTest.Apri(_opzioni);
            return query(contesto);
        }

        private void Scrivi(Action<PortPlannerDbContext> modifica)
        {
            using var contesto = ContestoDiTest.Apri(_opzioni);
            modifica(contesto);
            contesto.SaveChanges();
        }

        private T Comando<T>(T cmd, int daOggi, Slot slot) where T : ComandoSlot
        {
            cmd.BarcaId = Leggi(c => c.Barche.Single(b => b.Nome == "Barca A").Id);
            cmd.Data = Oggi.AddDays(daOggi);
            cmd.Slot = slot;
            cmd.TeamAttualeId = Leggi(c => c.AssegnazioniTeam
                .Where(a => a.BarcaId == cmd.BarcaId && a.Data == cmd.Data && a.Slot == slot)
                .Select(a => (Guid?)a.TeamId)
                .SingleOrDefault());
            cmd.Oggi = Oggi;
            cmd.Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6).AddHours(-1);
            return cmd;
        }

        // Dal seed: Elena Ricci è richiesta dal Team 2 (in attesa), Davide Longo è entrato con una richiesta accettata.
        private T InAttesa<T>(T cmd) where T : ComandoSlot => Comando(cmd, 2, Slot.Dalle12Alle18);
        private T Accettata<T>(T cmd) where T : ComandoSlot => Comando(cmd, 3, Slot.Dalle6Alle12);

        private Richiesta Di(string cognome, StatoRichiesta stato) => Leggi(c => c.Richieste
            .Single(r => r.Dipendente.Utente.Cognome == cognome && r.Stato == stato));

        private Richiesta Ricarica(Guid id) => Leggi(c => c.Richieste.Single(r => r.Id == id));

        private void Origine(ComandoSlot cmd, OrigineAssegnazione origine) => Scrivi(c => c.AssegnazioniTeam
            .Single(a => a.BarcaId == cmd.BarcaId && a.Data == cmd.Data && a.Slot == cmd.Slot).Origine = origine);

        private RipristinaSlotCommand Annulla(ComandoSlot fatto, EsitoSlotDTO esito, int daOggi, Slot slot)
        {
            var cmd = Comando(new RipristinaSlotCommand(), daOggi, slot);
            cmd.Precedente = esito.Precedente;
            cmd.NonLavorativo = esito.EraNonLavorativo;
            cmd.RichiestaIds = esito.RichiestaIds;
            return cmd;
        }

        [Fact]
        public async Task Rimuovendo_il_team_la_richiesta_in_attesa_si_annulla_e_annullando_torna()
        {
            var richiesta = Di("Ricci", StatoRichiesta.InAttesa);
            var cmd = InAttesa(new RimuoviTeamCommand());

            var esito = await Esegui(s => s.Handle(cmd));
            Assert.Equal(StatoRichiesta.Annullata, Ricarica(richiesta.Id).Stato);
            Assert.Contains(richiesta.Id, esito.RichiestaIds);

            await Esegui(s => s.Handle(Annulla(cmd, esito, 2, Slot.Dalle12Alle18)));

            Assert.Equal(StatoRichiesta.InAttesa, Ricarica(richiesta.Id).Stato);
        }

        [Fact]
        public async Task Rimuovendo_il_team_l_accettata_si_scollega_e_dopo_annulla_si_puo_ancora_annullare_l_accettazione()
        {
            var richiesta = Di("Longo", StatoRichiesta.Accettata);
            var originale = Leggi(c => c.AssegnazioniPersone.Single(p => p.Id == richiesta.AssegnazionePersonaId).AssegnatoIl);
            Assert.NotNull(originale);
            var cmd = Accettata(new RimuoviTeamCommand());
            Scrivi(c =>
            {
                var legacy = c.Richieste.Single(r => r.Id == richiesta.Id);
                legacy.AssegnazionePersonaIdStorico = null;
                legacy.AssegnazioneDipendenteIdStorico = null;
            });

            var esito = await Esegui(s => s.Handle(cmd));
            var scollegata = Ricarica(richiesta.Id);
            Assert.Null(scollegata.AssegnazionePersonaId);
            Assert.Equal(richiesta.AssegnazionePersonaId, scollegata.AssegnazionePersonaIdStorico);
            Assert.Equal(richiesta.DipendenteId, scollegata.AssegnazioneDipendenteIdStorico);
            Assert.Equal(StatoRichiesta.Accettata, Ricarica(richiesta.Id).Stato);

            await Esegui(s => s.Handle(Annulla(cmd, esito, 3, Slot.Dalle6Alle12)));
            var ricollegata = Ricarica(richiesta.Id);
            Assert.NotNull(ricollegata.AssegnazionePersonaId);
            Assert.Equal(originale, Leggi(c => c.AssegnazioniPersone.Single(p => p.Id == ricollegata.AssegnazionePersonaId).AssegnatoIl));
            Assert.NotEqual(richiesta.AssegnazionePersonaId, ricollegata.AssegnazionePersonaId);
            Assert.Equal(richiesta.AssegnazionePersonaId, ricollegata.AssegnazionePersonaIdStorico);

            using var contesto = ContestoDiTest.Apri(_opzioni);
            var annullata = await new RichiesteService(contesto).Handle(new AnnullaAccettazioneCommand
            {
                RichiestaId = richiesta.Id,
                DecisoreId = richiesta.DecisoreId.Value,
                Istante = cmd.Istante
            });
            Assert.Equal(StatoRichiesta.InAttesa, annullata.Stato);
        }

        [Fact]
        public async Task Sostituendo_il_team_si_toccano_solo_le_richieste_di_quello_che_esce()
        {
            var richiesta = Di("Ricci", StatoRichiesta.InAttesa);
            var cmd = InAttesa(new AssegnaTeamCommand { TeamId = Leggi(c => c.Team.Single(t => t.Nome == "Team 4").Id) });

            var esito = await Esegui(s => s.Handle(cmd));

            Assert.Equal(new[] { richiesta.Id }, esito.RichiestaIds);
            Assert.Equal(StatoRichiesta.Annullata, Ricarica(richiesta.Id).Stato);
            Assert.NotNull(Di("Longo", StatoRichiesta.Accettata).AssegnazionePersonaId);

            await Esegui(s => s.Handle(Annulla(cmd, esito, 2, Slot.Dalle12Alle18)));
            Assert.Equal(StatoRichiesta.InAttesa, Ricarica(richiesta.Id).Stato);
        }

        [Fact]
        public async Task Bloccando_un_turno_del_capogruppo_le_richieste_si_annullano()
        {
            var richiesta = Di("Ricci", StatoRichiesta.InAttesa);
            Origine(InAttesa(new BloccaSlotCommand()), OrigineAssegnazione.Capogruppo);
            var cmd = InAttesa(new BloccaSlotCommand());

            var esito = await Esegui(s => s.Handle(cmd));
            Assert.Equal(StatoRichiesta.Annullata, Ricarica(richiesta.Id).Stato);

            await Esegui(s => s.Handle(Annulla(cmd, esito, 2, Slot.Dalle12Alle18)));
            Assert.Equal(StatoRichiesta.InAttesa, Ricarica(richiesta.Id).Stato);
        }

        [Fact]
        public async Task Bloccando_un_turno_del_supervisore_non_cambia_nulla_nemmeno_annullando_o_sbloccando()
        {
            Origine(Accettata(new BloccaSlotCommand()), OrigineAssegnazione.Supervisore);
            var collegata = Di("Longo", StatoRichiesta.Accettata).AssegnazionePersonaId;
            var cmd = Accettata(new BloccaSlotCommand());

            var esito = await Esegui(s => s.Handle(cmd));
            Assert.Empty(esito.RichiestaIds);
            // Una differenza di data nello snapshot non deve scollegare la richiesta.
            esito.Precedente.Persone.Single(p => p.DipendenteId == Di("Longo", StatoRichiesta.Accettata).DipendenteId)
                .AssegnatoIl = cmd.Istante.AddMilliseconds(1);

            await Esegui(s => s.Handle(Annulla(cmd, esito, 3, Slot.Dalle6Alle12)));
            await Esegui(s => s.Handle(Accettata(new BloccaSlotCommand())));
            await Esegui(s => s.Handle(Accettata(new SbloccaSlotCommand())));

            Assert.Equal(collegata, Di("Longo", StatoRichiesta.Accettata).AssegnazionePersonaId);
        }

        [Fact]
        public async Task Le_richieste_annullate_escono_dalle_ore_con_richieste()
        {
            var persona = Di("Ricci", StatoRichiesta.InAttesa).DipendenteId;
            var cmd = InAttesa(new RimuoviTeamCommand());

            async Task<int> OreConRichieste()
            {
                using var contesto = ContestoDiTest.Apri(_opzioni);
                var ore = await new ValidazioneService(contesto).Query(
                    new RiepilogoOreQuery { DipendenteId = persona.Value, Data = cmd.Data, Istante = cmd.Istante });
                return ore.OreSettimanaConRichieste;
            }

            var prima = await OreConRichieste();
            await Esegui(s => s.Handle(cmd));

            Assert.Equal(prima - 6, await OreConRichieste());
        }

        [Fact]
        public async Task La_pagina_dice_quante_richieste_in_attesa_ha_il_turno()
        {
            var cmd = InAttesa(new RimuoviTeamCommand());
            using var contesto = ContestoDiTest.Apri(_opzioni);

            var pagina = await Servizio(contesto).Query(
                new DettaglioGiornoQuery { BarcaId = cmd.BarcaId, Data = cmd.Data, Istante = cmd.Istante });

            Assert.Equal(1, pagina.Slot.Single(s => s.Slot == Slot.Dalle12Alle18).RichiesteInAttesa);
        }

        [Fact]
        public async Task Chi_e_assente_resta_fuori_quando_si_assegna_il_team()
        {
            var cmd = Comando(new AssegnaTeamCommand { TeamId = Leggi(c => c.Team.Single(t => t.Nome == "Team 2").Id) },
                2, Slot.Dalle0Alle6);

            var esito = await Esegui(s => s.Handle(cmd));

            Assert.Contains("Anna Conti: in ferie", esito.Esclusi);
            var conti = Leggi(c => c.Dipendenti.Single(d => d.Utente.Cognome == "Conti").Id);
            Assert.False(Leggi(c => c.AssegnazioniPersone.Any(p => p.DipendenteId == conti
                && p.AssegnazioneTeam.Data == cmd.Data && p.AssegnazioneTeam.Slot == cmd.Slot)));
        }

        [Fact]
        public async Task Ripristinando_non_nasce_un_doppione()
        {
            var richiesta = Di("Ricci", StatoRichiesta.InAttesa);
            var cmd = InAttesa(new RimuoviTeamCommand());
            var esito = await Esegui(s => s.Handle(cmd));
            Scrivi(c => c.Richieste.Add(new Richiesta
            {
                DipendenteId = richiesta.DipendenteId, BarcaId = richiesta.BarcaId, Data = richiesta.Data,
                Slot = richiesta.Slot, Ruolo = richiesta.Ruolo, TeamRichiedenteId = richiesta.TeamRichiedenteId,
                TeamRichiedenteIdStorico = richiesta.TeamRichiedenteIdStorico,
                TeamRichiedenteNomeStorico = richiesta.TeamRichiedenteNomeStorico,
                RichiedenteId = richiesta.RichiedenteId, DestinatarioId = richiesta.DestinatarioId,
                Stato = StatoRichiesta.InAttesa
            }));

            await Esegui(s => s.Handle(Annulla(cmd, esito, 2, Slot.Dalle12Alle18)));

            Assert.Equal(StatoRichiesta.Annullata, Ricarica(richiesta.Id).Stato);
        }
    }
}
