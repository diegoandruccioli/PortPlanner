using System.Net;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;

namespace PortPlanner.Tests
{
    public class LavoratoriR4Tests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly DateTimeOffset Istante = new(2026, 11, 17, 8, 0, 0, TimeSpan.FromHours(1));

        private static PortPlannerDbContext Contesto()
        {
            var db = ContestoDiTest.ConSeed(Oggi);
            db.ChangeTracker.Clear();
            return db;
        }

        private static AnagraficaService Anagrafica(PortPlannerDbContext db) =>
            new(db, ServiziDiTest.Validazione(db));

        private static DatiLavoratore Dati(TipoContratto tipo) => new()
        {
            Nome = " Giulia ", Cognome = " Bassi ", Email = " GUI.BASSI@PORTPLANNER.IT ",
            TipoContratto = tipo, OreSettimanali = 38, RuoloPrincipale = Ruolo.Gruista,
            RuoliAggiuntivi = new[] { Ruolo.Muletista, Ruolo.Operaio, Ruolo.Muletista },
            Gru = Oggi.AddDays(40), Muletto = Oggi.AddDays(5),
            Preferenze = new[] { Slot.Dalle6Alle12 }
        };

        [Theory]
        [InlineData(TipoContratto.AContratto, 38)]
        [InlineData(TipoContratto.AChiamata, null)]
        public async Task Crea_profilo_account_e_preferenze_con_un_solo_salvataggio(TipoContratto tipo, int? ore)
        {
            using var db = Contesto();
            var servizio = Anagrafica(db);
            var dati = Dati(tipo);
            var risultato = await servizio.Handle(new SalvaLavoratoreCommand { Dati = dati, Oggi = Oggi });
            var id = risultato.Id.Value;
            var d = await db.Dipendenti.Include(x => x.Utente).SingleAsync(x => x.Id == id);
            Assert.Null(d.TeamId);
            Assert.False(d.Utente.IsSupervisore);
            Assert.Equal("gui.bassi@portplanner.it", d.Utente.Email);
            Assert.True(d.Utente.IsMatchWithPassword(DataGenerator.PasswordDiProva));
            Assert.Equal(ore, d.OreSettimanali);
            Assert.Equal(Slot.Dalle6Alle12, (await db.PreferenzeSlot.SingleAsync(p => p.DipendenteId == id)).Slot);
            var dettaglio = await servizio.Query(new DettaglioDipendenteQuery { DipendenteId = id, Oggi = Oggi });
            Assert.Equal(Ruolo.Gruista, dettaglio.Ruoli[0]);
            Assert.Contains(Ruolo.Muletista, dettaglio.Ruoli);
            Assert.Equal(StatoPatente.Valida, dettaglio.Patenti[0].Stato);
            Assert.Equal(StatoPatente.InScadenza, dettaglio.Patenti[1].Stato);

            var duplicato = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizio.Handle(new SalvaLavoratoreCommand { Dati = dati, Oggi = Oggi }));
            Assert.Equal("L'indirizzo email è già in uso.", duplicato.Message);
            Assert.Equal(1, await db.Utenti.CountAsync(u => u.Email == d.Utente.Email));
            await servizio.Handle(new EliminaLavoratoreCommand
            {
                Id = id,
                Versione = risultato.Versione,
                Istante = Istante,
                AnnullaCreazione = true
            });
            Assert.False(await db.Utenti.AnyAsync(u => u.Id == d.UtenteId));
        }

        [Fact]
        public async Task Modifica_e_undo_conservano_account_e_contratto()
        {
            using var db = Contesto();
            var servizio = Anagrafica(db);
            var creato = await servizio.Handle(new SalvaLavoratoreCommand
            {
                Dati = Dati(TipoContratto.AContratto),
                Oggi = Oggi
            });
            var id = creato.Id.Value;
            var dati = await servizio.Query(new DatiLavoratoreQuery { DipendenteId = id });
            dati.Email = " nuova@portplanner.it ";
            dati.TipoContratto = TipoContratto.AChiamata;
            dati.OreSettimanali = 36;
            dati.RuoloPrincipale = Ruolo.Muletista;
            dati.Gru = null;
            dati.Muletto = Oggi.AddDays(-1);
            var aggiornato = await servizio.Handle(new SalvaLavoratoreCommand
            {
                DipendenteId = id,
                Dati = dati,
                Oggi = Oggi
            });
            Assert.Equal(id, aggiornato.Id);
            var conflitto = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizio.Handle(new SalvaLavoratoreCommand { DipendenteId = id, Dati = dati, Oggi = Oggi }));
            Assert.Equal("I dati sono cambiati. Riapri la scheda prima di salvare.", conflitto.Message);
            var dettaglio = await servizio.Query(new DettaglioDipendenteQuery { DipendenteId = id, Oggi = Oggi });
            Assert.Equal("nuova@portplanner.it", dettaglio.Email);
            Assert.Equal(TipoContratto.AContratto, dettaglio.TipoContratto);
            Assert.Equal(36, dettaglio.OreSettimanali);
            Assert.Null(dettaglio.Patenti[0].Stato);
            Assert.Equal(StatoPatente.Scaduta, dettaglio.Patenti[1].Stato);
            var ripristinato = await servizio.Handle(new SalvaLavoratoreCommand
            {
                DipendenteId = id,
                Dati = aggiornato.Precedenti,
                Oggi = Oggi
            });
            Assert.Equal(id, ripristinato.Id);
            Assert.Equal("gui.bassi@portplanner.it", (await servizio.Query(new DatiLavoratoreQuery
            {
                DipendenteId = id
            })).Email);
        }

        [Fact]
        public async Task Eliminazione_scollega_richieste_e_respinge_anteprima_superata()
        {
            using var db = Contesto();
            var servizio = Anagrafica(db);
            var id = (await servizio.Handle(new SalvaLavoratoreCommand
            {
                Dati = Dati(TipoContratto.AChiamata),
                Oggi = Oggi
            })).Id.Value;
            var prima = await servizio.Query(new AnteprimaEliminazioneQuery { Id = id, Istante = Istante });
            var team = await db.Team.FirstAsync();
            var supervisore = await db.Utenti.SingleAsync(u => u.IsSupervisore);
            var barche = await db.Barche.Take(2).ToListAsync();
            foreach (var barca in barche)
            {
                db.Richieste.Add(new Richiesta
                {
                    DipendenteId = id, BarcaId = barca.Id, TeamRichiedenteId = team.Id,
                    TeamRichiedenteNomeStorico = team.Nome, RichiedenteId = supervisore.Id, DestinatarioId = supervisore.Id,
                    Data = Oggi.AddDays(1), Stato = StatoRichiesta.InAttesa
                });
            }
            await db.SaveChangesAsync();
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizio.Handle(new EliminaLavoratoreCommand
                {
                    Id = id,
                    Versione = prima.Versione,
                    Istante = Istante
                }));
            var ultima = await servizio.Query(new AnteprimaEliminazioneQuery { Id = id, Istante = Istante });
            Assert.Equal(2, ultima.RichiestePendenti);
            await servizio.Handle(new EliminaLavoratoreCommand
            {
                Id = id,
                Versione = ultima.Versione,
                Istante = Istante
            });
            Assert.False(await db.Dipendenti.AnyAsync(d => d.Id == id));
            Assert.All(await db.Richieste.Where(r => r.DipendenteIdStorico == id).ToListAsync(), r =>
            {
                Assert.Null(r.DipendenteId);
                Assert.Equal(StatoRichiesta.Annullata, r.Stato);
            });
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Elimina_capogruppo_con_sostituzione_o_archiviazione(bool ultimo)
        {
            using var db = Contesto();
            var servizio = Anagrafica(db);
            var d = (await servizio.Handle(new SalvaLavoratoreCommand
            {
                Dati = Dati(TipoContratto.AContratto),
                Oggi = Oggi
            })).Id.Value;
            var team = await new TeamService(db).Handle(new CreaTeamCommand { Nome = "Team R4", CapogruppoId = d });
            Guid? sostituto = null;
            if (!ultimo)
            {
                var membro = await db.Dipendenti.FirstAsync(x => x.Id != d && x.TeamId == null && x.TipoContratto == TipoContratto.AContratto);
                membro.TeamId = team.Id;
                sostituto = membro.Id;
                await db.SaveChangesAsync();
            }
            var preview = await servizio.Query(new AnteprimaEliminazioneQuery { Id = d, Istante = Istante });
            Assert.Equal(ultimo, preview.ArchiviaTeam);
            if (!ultimo)
                await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                    servizio.Handle(new EliminaLavoratoreCommand
                    {
                        Id = d,
                        Versione = preview.Versione,
                        Istante = Istante
                    }));
            await servizio.Handle(new EliminaLavoratoreCommand
            {
                Id = d,
                SostitutoId = sostituto,
                Versione = preview.Versione,
                Istante = Istante
            });
            Assert.Equal(sostituto, team.CapogruppoId);
            Assert.Equal(ultimo, team.DataArchiviazione.HasValue);
            Assert.False(await db.Dipendenti.AnyAsync(x => x.Id == d));
        }

        [Fact]
        public async Task Turni_sono_ordinati_e_lo_storico_degli_altri_rimane()
        {
            using var db = Contesto();
            var servizio = Anagrafica(db);
            var dati = Dati(TipoContratto.AContratto);
            dati.Muletto = null;
            var id = (await servizio.Handle(new SalvaLavoratoreCommand { Dati = dati, Oggi = Oggi })).Id.Value;
            var team = await db.Team.FirstAsync();
            var collega = team.CapogruppoId.Value;
            var barca = await db.Barche.FirstAsync();
            var assegnazioni = Enumerable.Range(-1, 7).Select(i => new AssegnazioneTeam
            {
                BarcaId = barca.Id, TeamId = team.Id, Data = Oggi.AddDays(i), Slot = Slot.Dalle12Alle18,
                Persone =
                {
                    new AssegnazionePersona { DipendenteId = id, Ruolo = Ruolo.Muletista },
                    new AssegnazionePersona { DipendenteId = collega, Ruolo = Ruolo.Operaio }
                }
            }).ToArray();
            db.AssegnazioniTeam.AddRange(assegnazioni);
            await db.SaveChangesAsync();
            var turnoAccettato = assegnazioni[1].Persone.First(p => p.DipendenteId == id);
            var utente = await db.Utenti.SingleAsync(u => u.IsSupervisore);
            var richiesta = new Richiesta
            {
                DipendenteId = id, BarcaId = barca.Id, Data = Oggi, Slot = Slot.Dalle12Alle18,
                RichiedenteId = utente.Id, DestinatarioId = utente.Id,
                TeamRichiedenteId = team.Id, TeamRichiedenteNomeStorico = team.Nome,
                AssegnazionePersonaId = turnoAccettato.Id, Stato = StatoRichiesta.Accettata
            };
            db.Richieste.Add(richiesta);
            await db.SaveChangesAsync();
            var turni = await servizio.Query(new TurniLavoratoreQuery { DipendenteId = id, Istante = Istante });
            Assert.Single(turni.Passati);
            Assert.Equal(6, turni.Futuri.Count);
            Assert.Equal(Oggi.AddDays(4), turni.Futuri.Take(5).Last().Data);
            Assert.Contains("senza patente", turni.Futuri[0].Anomalia);
            Assert.NotEmpty(turni.Futuri[0].Sito);

            var preview = await servizio.Query(new AnteprimaEliminazioneQuery { Id = id, Istante = Istante });
            Assert.Equal(6, preview.TurniFuturi);
            await servizio.Handle(new EliminaLavoratoreCommand
            {
                Id = id,
                Versione = preview.Versione,
                Istante = Istante
            });
            Assert.False(await db.AssegnazioniPersone.AnyAsync(p => p.DipendenteId == id));
            foreach (var turno in assegnazioni)
                Assert.True(await db.AssegnazioniPersone.AnyAsync(p => p.AssegnazioneTeamId == turno.Id && p.DipendenteId == collega));
            Assert.Equal(StatoRichiesta.Accettata, richiesta.Stato);
            Assert.Null(richiesta.AssegnazionePersonaId);
            Assert.Equal(turnoAccettato.Id, richiesta.AssegnazionePersonaIdStorico);
        }

        [Fact]
        public async Task Cambio_team_invalida_la_conferma_gia_aperta()
        {
            using var db = Contesto();
            var servizio = Anagrafica(db);
            var id = (await servizio.Handle(new SalvaLavoratoreCommand
            {
                Dati = Dati(TipoContratto.AContratto),
                Oggi = Oggi
            })).Id.Value;
            var preview = await servizio.Query(new AnteprimaEliminazioneQuery { Id = id, Istante = Istante });
            var team = await db.Team.FirstAsync();
            await new TeamService(db).Handle(new ModificaAppartenenzaTeamCommand
            {
                DipendenteId = id, DestinazioneId = team.Id, VersioneDestinazione = team.Versione, Istante = Istante
            });
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizio.Handle(new EliminaLavoratoreCommand
                {
                    Id = id,
                    Versione = preview.Versione,
                    Istante = Istante
                }));
            Assert.True(await db.Dipendenti.AnyAsync(d => d.Id == id && d.TeamId == team.Id));
        }
    }

    public class LavoratoriR4WebTests : AppWebDiTest
    {
        [Fact]
        public async Task Annulla_modifica_con_versione_obsoleta_risponde_409_e_conserva_i_dati_piu_recenti()
        {
            using var client = await Collegato("mario.rossi@portplanner.it");
            var servizio = new AnagraficaService(Db, ServiziDiTest.Validazione(Db));
            var oggi = ContestoDiTest.Oggi;
            var creato = await servizio.Handle(new SalvaLavoratoreCommand
            {
                Dati = new DatiLavoratore
                {
                    Nome = "Giulia", Cognome = "Prova", Email = "undo-versione@portplanner.it",
                    RuoloPrincipale = Ruolo.Operaio, TipoContratto = TipoContratto.AChiamata
                },
                Oggi = oggi
            });
            var id = creato.Id.Value;
            var query = new DatiLavoratoreQuery { DipendenteId = id };
            var iniziali = await servizio.Query(query);
            using var modifica = await client.PostAsync($"/Supervisore/Utenti/Salva?id={id}",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["Nome"] = "Giuliana", ["Cognome"] = iniziali.Cognome, ["Email"] = iniziali.Email,
                    ["RuoloPrincipale"] = nameof(Ruolo.Operaio), ["Versione"] = iniziali.Versione
                }));
            Assert.Equal(HttpStatusCode.Redirect, modifica.StatusCode);

            Db.ChangeTracker.Clear();
            var aggiornati = await servizio.Query(query);
            Assert.Equal("Giuliana", aggiornati.Nome);
            aggiornati.Nome = "Giulia Maria";
            await servizio.Handle(new SalvaLavoratoreCommand { DipendenteId = id, Dati = aggiornati, Oggi = oggi });

            using var annulla = await client.PostAsync($"/Supervisore/Utenti/AnnullaModifica?id={id}", null);

            Assert.Equal(HttpStatusCode.Conflict, annulla.StatusCode);
            Assert.Equal("I dati sono cambiati e non possono essere ripristinati.", await annulla.Content.ReadAsStringAsync());
            Assert.Equal("Giulia Maria", (await servizio.Query(query)).Nome);
        }
    }
}
