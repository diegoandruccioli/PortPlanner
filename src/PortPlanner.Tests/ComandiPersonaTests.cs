using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Tests
{
    // I comandi della 2.1: aggiungi, sostituisci, rimuovi e annulla.
    public class ComandiPersonaTests
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);

        private readonly DbContextOptions<PortPlannerDbContext> _opzioni =
            new DbContextOptionsBuilder<PortPlannerDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

        private readonly TeamMutationGate _gate = new();

        public ComandiPersonaTests()
        {
            using var contesto = new PortPlannerDbContext(_opzioni);
            DataGenerator.Initialize(contesto, Oggi);
        }

        // Ogni comando ha il suo contesto, come una richiesta web.
        private async Task<EsitoPersonaDTO> Esegui(Func<PianificazioneService, Task<EsitoPersonaDTO>> comando)
        {
            using var contesto = new PortPlannerDbContext(_opzioni);
            return await comando(new PianificazioneService(contesto, new ValidazioneService(contesto), new RichiesteService(contesto, _gate),
                new AssenzeService(contesto), new AvvisiService(contesto), _gate));
        }

        private T Leggi<T>(Func<PortPlannerDbContext, T> query)
        {
            using var contesto = new PortPlannerDbContext(_opzioni);
            return query(contesto);
        }

        private Guid Persona(string cognome) => Leggi(c => c.Dipendenti.Single(d => d.Utente.Cognome == cognome).Id);

        private T Comando<T>(T cmd, int daOggi = 0, Slot slot = Slot.Dalle6Alle12) where T : ComandoPersona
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

        private List<(Guid Id, Ruolo Ruolo)> NelloSlot(ComandoSlot cmd) => Leggi(c => c.AssegnazioniPersone
            .Where(p => p.AssegnazioneTeam.BarcaId == cmd.BarcaId && p.AssegnazioneTeam.Data == cmd.Data && p.AssegnazioneTeam.Slot == cmd.Slot)
            .AsEnumerable()
            .Select(p => (p.DipendenteId, p.Ruolo))
            .ToList());

        private AssegnazioneTeam Turno(ComandoSlot cmd) => Leggi(c => c.AssegnazioniTeam
            .Single(a => a.BarcaId == cmd.BarcaId && a.Data == cmd.Data && a.Slot == cmd.Slot));

        private Richiesta RichiestaDiLongo() => Leggi(c => c.Richieste
            .Single(r => r.Stato == StatoRichiesta.Accettata && r.Dipendente.Utente.Cognome == "Longo"));

        // Il turno dove il seed ha Davide Longo, entrato con una richiesta accettata.
        private T ComandoDiLongo<T>(T cmd) where T : ComandoPersona => Comando(cmd, daOggi: 3);

        [Fact]
        public async Task Aggiungendo_la_persona_entra_e_il_turno_resta_della_sua_origine()
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Pini"), Ruolo = Ruolo.Operaio });
            var origine = Turno(cmd).Origine;

            var esito = await Esegui(s => s.Handle(cmd));

            Assert.Contains((cmd.DipendenteId, Ruolo.Operaio), NelloSlot(cmd));
            Assert.Equal(cmd.DipendenteId, esito.Entrato);
            Assert.Equal(OrigineAssegnazione.Capogruppo, origine);
            Assert.Equal(origine, Turno(cmd).Origine);
        }

        [Fact]
        public async Task I_comandi_2_1_attendono_il_gate_condiviso_e_leggono_lo_stato_dopo_il_rilascio()
        {
            var aggiunta = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Pini"), Ruolo = Ruolo.Operaio });
            var prima = NelloSlot(aggiunta).ToHashSet();
            Task<EsitoPersonaDTO> operazione;
            using (await _gate.EntraAsync())
            {
                operazione = Esegui(s => s.Handle(aggiunta));
                Assert.False(operazione.IsCompleted);
                Assert.True(prima.SetEquals(NelloSlot(aggiunta)));
            }

            var esito = await operazione;
            Assert.Contains((aggiunta.DipendenteId, Ruolo.Operaio), NelloSlot(aggiunta));
            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand { Entrato = esito.Entrato })));
            Assert.True(prima.SetEquals(NelloSlot(aggiunta)));
        }

        [Fact]
        public async Task Chi_e_gia_nello_slot_non_si_aggiunge_con_un_altro_ruolo()
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Conti"), Ruolo = Ruolo.Operaio });

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(cmd)));
        }

        [Fact]
        public async Task Chi_lavora_su_un_altro_sito_nello_stesso_slot_non_si_aggiunge()
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Pini"), Ruolo = Ruolo.Operaio });
            using (var contesto = new PortPlannerDbContext(_opzioni))
            {
                contesto.AssegnazioniTeam.Add(new AssegnazioneTeam
                {
                    BarcaId = contesto.Barche.Single(b => b.Nome == "Barca B").Id,
                    Data = cmd.Data,
                    Slot = cmd.Slot,
                    TeamId = contesto.Team.Single(t => t.Nome == "Team 5").Id,
                    Persone = { new AssegnazionePersona { DipendenteId = cmd.DipendenteId, Ruolo = Ruolo.Operaio } }
                });
                contesto.SaveChanges();
            }

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(cmd)));

            Assert.Contains("Sito 2", errore.Message);
        }

        [Fact]
        public async Task Un_ruolo_fuori_competenza_si_inserisce_con_anomalia()
        {
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Pini"), Ruolo = Ruolo.Gruista });

            var esito = await Esegui(s => s.Handle(cmd));

            Assert.Contains((cmd.DipendenteId, Ruolo.Gruista), NelloSlot(cmd));
            Assert.Equal("Assegnato come gruista senza competenza né patente gru", esito.AnomaliaDiRuolo);
        }

        [Fact]
        public async Task In_un_giorno_passato_o_senza_team_non_si_cambia_nulla()
        {
            var vuoto = Comando(new AggiungiPersonaCommand { DipendenteId = Persona("Pini"), Ruolo = Ruolo.Operaio },
                slot: Slot.Dalle12Alle18);
            var passato = Comando(new RimuoviPersonaCommand { DipendenteId = Persona("Fontana") });
            passato.Oggi = Oggi.AddDays(1);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(vuoto)));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(passato)));
        }

        [Fact]
        public async Task Rimuovendo_e_annullando_torna_con_lo_stesso_ruolo()
        {
            var cmd = Comando(new RimuoviPersonaCommand { DipendenteId = Persona("Neri") });
            var prima = NelloSlot(cmd);

            var esito = await Esegui(s => s.Handle(cmd));
            Assert.DoesNotContain(NelloSlot(cmd), p => p.Id == cmd.DipendenteId);
            Assert.Equal("Giorgio Neri", esito.NomeUscito);

            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand { Uscito = esito.Uscito, RichiestaIds = esito.RichiestaIds })));

            Assert.Equal(prima.OrderBy(p => p.Id), NelloSlot(cmd).OrderBy(p => p.Id));
        }

        [Fact]
        public async Task Sostituendo_chi_entra_prende_il_ruolo_e_annullando_torna_tutto()
        {
            var cmd = Comando(new SostituisciPersonaCommand { EsceId = Persona("Fontana"), EntraId = Persona("Pini") });
            var prima = NelloSlot(cmd);

            var esito = await Esegui(s => s.Handle(cmd));
            Assert.Contains((cmd.EntraId, Ruolo.Operaio), NelloSlot(cmd));
            Assert.DoesNotContain(NelloSlot(cmd), p => p.Id == cmd.EsceId);

            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand
            {
                Entrato = esito.Entrato, Uscito = esito.Uscito, RichiestaIds = esito.RichiestaIds
            })));

            Assert.Equal(prima.OrderBy(p => p.Id), NelloSlot(cmd).OrderBy(p => p.Id));
        }

        [Fact]
        public async Task Una_sostituzione_rifiutata_lascia_lo_slot_e_le_richieste_come_prima()
        {
            var cmd = ComandoDiLongo(new SostituisciPersonaCommand { EsceId = Persona("Longo"), EntraId = Persona("Longo") });
            var collegata = RichiestaDiLongo().AssegnazionePersonaId;

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(cmd)));

            Assert.Contains(NelloSlot(cmd), p => p.Id == cmd.EsceId);
            Assert.Equal(collegata, RichiestaDiLongo().AssegnazionePersonaId);
        }

        [Fact]
        public async Task Rimuovendo_la_richiesta_accettata_si_scollega_e_annullando_si_ricollega()
        {
            var cmd = ComandoDiLongo(new RimuoviPersonaCommand { DipendenteId = Persona("Longo") });

            var esito = await Esegui(s => s.Handle(cmd));

            Assert.Equal(new[] { RichiestaDiLongo().Id }, esito.RichiestaIds);
            Assert.Null(RichiestaDiLongo().AssegnazionePersonaId);

            await Esegui(s => s.Handle(ComandoDiLongo(new AnnullaPersonaCommand { Uscito = esito.Uscito, RichiestaIds = esito.RichiestaIds })));

            var richiesta = RichiestaDiLongo();
            var assegnazione = Leggi(c => c.AssegnazioniPersone.Include(p => p.AssegnazioneTeam)
                .Single(p => p.Id == richiesta.AssegnazionePersonaId));
            Assert.Equal(cmd.DipendenteId, assegnazione.DipendenteId);
            Assert.Equal(cmd.Data, assegnazione.AssegnazioneTeam.Data);
        }

        [Fact]
        public async Task Sostituendo_chi_era_entrato_con_una_richiesta_la_si_scollega_e_annullando_si_ricollega()
        {
            var cmd = ComandoDiLongo(new SostituisciPersonaCommand { EsceId = Persona("Longo"), EntraId = Persona("Pini") });

            var esito = await Esegui(s => s.Handle(cmd));
            Assert.Null(RichiestaDiLongo().AssegnazionePersonaId);

            await Esegui(s => s.Handle(ComandoDiLongo(new AnnullaPersonaCommand
            {
                Entrato = esito.Entrato, Uscito = esito.Uscito, RichiestaIds = esito.RichiestaIds
            })));

            Assert.NotNull(RichiestaDiLongo().AssegnazionePersonaId);
        }

        [Fact]
        public async Task Annullando_non_si_ripristinano_richieste_di_un_altro_slot()
        {
            var rimozione = ComandoDiLongo(new RimuoviPersonaCommand { DipendenteId = Persona("Longo") });
            var esito = await Esegui(s => s.Handle(rimozione));
            var annullata = Leggi(c => c.Richieste.First(r => r.Stato == StatoRichiesta.Annullata).Id);
            var altrove = Comando(new RimuoviPersonaCommand { DipendenteId = Persona("Fontana") });
            var uscita = await Esegui(s => s.Handle(altrove));

            await Esegui(s => s.Handle(Comando(new AnnullaPersonaCommand
            {
                Uscito = uscita.Uscito, RichiestaIds = esito.RichiestaIds.Append(annullata).ToList()
            })));

            Assert.Null(RichiestaDiLongo().AssegnazionePersonaId);
            Assert.Equal(StatoRichiesta.Annullata, Leggi(c => c.Richieste.Single(r => r.Id == annullata).Stato));
        }

        [Fact]
        public async Task Senza_la_patente_si_aggiunge_con_anomalia()
        {
            var id = Leggi(c => c.Dipendenti
                .Where(d => d.RuoloPrincipale == Ruolo.Gruista && !d.Patenti.Any(p => p.Tipo == TipoPatente.Gru))
                .Select(d => d.Id)
                .First());
            var cmd = Comando(new AggiungiPersonaCommand { DipendenteId = id, Ruolo = Ruolo.Gruista }, daOggi: 3);

            var esito = await Esegui(s => s.Handle(cmd));

            Assert.Equal("Assegnato come gruista senza patente gru", esito.AnomaliaDiRuolo);
        }
    }
}
