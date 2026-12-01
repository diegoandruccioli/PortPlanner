using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.EntityFrameworkCore.Diagnostics;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Tests
{
    public class TeamServiceTests
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);

        private static DbContextOptions<PortPlannerDbContext> Opzioni() =>
            new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

        private static PortPlannerDbContext ContestoConSeed(DbContextOptions<PortPlannerDbContext> options = null)
        {
            options ??= Opzioni();
            var context = new PortPlannerDbContext(options);
            DataGenerator.Initialize(context, Oggi);
            return context;
        }

        private static TeamService Servizio(PortPlannerDbContext context) => new(context);

        private static PianificazioneService Pianificazione(PortPlannerDbContext db, TeamMutationGate gate = null) =>
            new(db, new ValidazioneService(db), new RichiesteService(db, gate),
                new AssenzeService(db), new AvvisiService(db), gate);

        private static Team TeamSeed(PortPlannerDbContext context, string nome) => context.Team
            .Include(t => t.Membri)
            .Single(t => t.Nome == nome);

        private static Richiesta NuovaRichiesta(PortPlannerDbContext context, Team team, StatoRichiesta stato,
            DateOnly data, Slot slot, AssegnazionePersona assegnazione = null)
        {
            var supervisore = context.Utenti.Single(u => u.IsSupervisore);
            var dipendente = assegnazione == null
                ? context.Dipendenti.First(d => d.TeamId == team.Id)
                : context.Dipendenti.Single(d => d.Id == assegnazione.DipendenteId);
            var barca = assegnazione == null
                ? context.Barche.First()
                : context.Barche.Single(b => b.Id == context.AssegnazioniTeam.Single(a => a.Id == assegnazione.AssegnazioneTeamId).BarcaId);
            return new Richiesta
            {
                Id = Guid.NewGuid(),
                Dipendente = dipendente,
                Barca = barca,
                Data = data,
                Slot = slot,
                Ruolo = assegnazione?.Ruolo ?? Ruolo.Operaio,
                TeamRichiedente = team,
                TeamRichiedenteId = team.Id,
                TeamRichiedenteIdStorico = team.Id,
                TeamRichiedenteNomeStorico = team.Nome,
                Richiedente = supervisore,
                Destinatario = supervisore,
                Stato = stato,
                AssegnazionePersona = assegnazione,
                AssegnazionePersonaId = assegnazione?.Id
            };
        }

        [Fact]
        public async Task Elenco_mostra_l_assenza_approvata_del_capogruppo_nel_periodo_inclusivo()
        {
            using var context = ContestoConSeed();
            var servizio = Servizio(context);
            async Task<AssenzaDelGiornoDTO> Assenza(int offset) =>
                (await servizio.Query(new ElencoTeamQuery { DataRiferimento = Oggi.AddDays(offset) }))
                    .Single(t => t.Nome == "Team 2").AssenzaCapogruppo;

            Assert.Null(await Assenza(1));
            var assenza = await Assenza(2);
            Assert.Equal(TipoAssenza.Ferie, assenza.Tipo);
            Assert.Equal(Oggi.AddDays(2), assenza.Dal);
            Assert.Equal(Oggi.AddDays(4), assenza.Al);
            Assert.NotNull(await Assenza(4));
            Assert.Null(await Assenza(5));
        }

        [Fact]
        public async Task Crea_team_con_capogruppo_senza_team_che_diventa_primo_membro()
        {
            using var context = ContestoConSeed();
            var marta = context.Dipendenti.Single(d => d.Utente.Cognome == "Pini");

            var team = await Servizio(context).Handle(new CreaTeamCommand
            {
                Nome = "  Team nuovo  ",
                CapogruppoId = marta.Id
            });

            Assert.Equal("Team nuovo", team.Nome);
            Assert.Equal(marta.Id, team.CapogruppoId);
            Assert.Equal(team.Id, marta.TeamId);
            Assert.Single(await context.Dipendenti.Where(d => d.TeamId == team.Id).ToListAsync());
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task Rifiuta_nome_team_vuoto(string nome)
        {
            using var context = ContestoConSeed();
            var marta = context.Dipendenti.Single(d => d.Utente.Cognome == "Pini");

            var errore = await Assert.ThrowsAsync<InvalidOperationException>(() => Servizio(context).Handle(new CreaTeamCommand
            {
                Nome = nome,
                CapogruppoId = marta.Id
            }));

            Assert.Contains("nome", errore.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(5, await context.Team.CountAsync());
            Assert.Null(marta.TeamId);
        }

        [Fact]
        public async Task Rifiuta_creazione_senza_capogruppo_esistente_e_con_un_lavoratore_gia_in_team()
        {
            using var context = ContestoConSeed();
            var servizio = Servizio(context);

            await Assert.ThrowsAsync<InvalidOperationException>(() => servizio.Handle(new CreaTeamCommand
            {
                Nome = "Team non valido",
                CapogruppoId = Guid.Empty
            }));

            var dipendenteGiaAssegnato = context.Dipendenti.First(d => d.TeamId != null);
            await Assert.ThrowsAsync<InvalidOperationException>(() => servizio.Handle(new CreaTeamCommand
            {
                Nome = "Team duplicato",
                CapogruppoId = dipendenteGiaAssegnato.Id
            }));
            Assert.Equal(5, await context.Team.CountAsync());
        }

        [Fact]
        public async Task Modifica_nome_e_capogruppo_solo_tra_i_membri()
        {
            using var context = ContestoConSeed();
            var team = TeamSeed(context, "Team 1");
            var nuovoCapogruppo = team.Membri.First(d => d.Id != team.CapogruppoId);

            var aggiornato = await Servizio(context).Handle(new ModificaTeamCommand
            {
                TeamId = team.Id,
                Nome = "Team aggiornato",
                CapogruppoId = nuovoCapogruppo.Id
            });

            Assert.Equal("Team aggiornato", aggiornato.Nome);
            Assert.Equal(nuovoCapogruppo.Id, aggiornato.CapogruppoId);
            Assert.Equal(team.Membri.Count, await context.Dipendenti.CountAsync(d => d.TeamId == team.Id));
        }

        [Fact]
        public async Task Rifiuta_capogruppo_che_non_appartiene_al_team()
        {
            using var context = ContestoConSeed();
            var team = TeamSeed(context, "Team 1");
            var marta = context.Dipendenti.Single(d => d.Utente.Cognome == "Pini");

            await Assert.ThrowsAsync<InvalidOperationException>(() => Servizio(context).Handle(new ModificaTeamCommand
            {
                TeamId = team.Id,
                Nome = team.Nome,
                CapogruppoId = marta.Id
            }));
            Assert.Equal(team.CapogruppoId, context.Team.Single(t => t.Id == team.Id).CapogruppoId);
        }

        [Fact]
        public async Task Rifiuta_modifica_con_nome_vuoto_senza_modificare_il_team()
        {
            using var context = ContestoConSeed();
            var team = TeamSeed(context, "Team 1");

            await Assert.ThrowsAsync<InvalidOperationException>(() => Servizio(context).Handle(new ModificaTeamCommand
            {
                TeamId = team.Id,
                Nome = " ",
                CapogruppoId = team.CapogruppoId
            }));

            Assert.Equal("Team 1", context.Team.Single(t => t.Id == team.Id).Nome);
        }

        [Fact]
        public async Task Elenco_calcola_composizione_e_anomalie_alla_data_richiesta()
        {
            using var context = ContestoConSeed();
            var teams = await Servizio(context).Query(new ElencoTeamQuery { DataRiferimento = Oggi });
            var team2 = Assert.Single(teams.Where(t => t.Nome == "Team 2"));

            Assert.Equal(team2.NumeroMembri, team2.NumeroGruisti + team2.NumeroMulettisti + team2.NumeroOperai);
            Assert.Equal(team2.Membri.Count(m => m.RuoloPrincipale == Ruolo.Gruista), team2.NumeroGruisti);
            Assert.Equal(team2.Membri.Count(m => m.RuoloPrincipale == Ruolo.Muletista), team2.NumeroMulettisti);
            Assert.Equal(team2.Membri.Count(m => m.RuoloPrincipale == Ruolo.Operaio), team2.NumeroOperai);
            Assert.Contains(teams.SelectMany(t => t.Anomalie), a => a.Contains("in scadenza"));
        }

        [Fact]
        public async Task Elimina_team_mantiene_membri_senza_team_e_libera_barche_e_slot()
        {
            using var context = ContestoConSeed();
            var team = TeamSeed(context, "Team 3");
            var id = team.Id;
            var membri = team.Membri.Select(d => d.Id).ToList();
            var assegnazioni = await context.AssegnazioniTeam.CountAsync(a => a.TeamId == id);
            var barcaGestita = await context.GestioniBarche.SingleAsync(g => g.TeamGestoreId == id);
            Assert.True(assegnazioni > 0);

            var nome = await Servizio(context).Handle(new EliminaTeamCommand
            {
                TeamId = id,
                Istante = RichiesteTempo.InizioSlot(Oggi.AddDays(10), Slot.Dalle0Alle6)
            });

            Assert.Equal("Team 3", nome);
            Assert.False(await context.Team.AnyAsync(t => t.Id == id));
            Assert.Equal(membri.Count, await context.Dipendenti.CountAsync(d => membri.Contains(d.Id)));
            Assert.All(await context.Dipendenti.Where(d => membri.Contains(d.Id)).ToListAsync(), d => Assert.Null(d.TeamId));
            Assert.Empty(await context.AssegnazioniTeam.Where(a => a.TeamId == id).ToListAsync());
            Assert.Null((await context.GestioniBarche.SingleAsync(g => g.BarcaId == barcaGestita.BarcaId)).TeamGestoreId);
        }

        [Fact]
        public async Task Elimina_team_con_richieste_scadute_e_ritirate_mantenendo_snapshot_storici()
        {
            using var context = ContestoConSeed();
            var team = TeamSeed(context, "Team 3");
            var scaduta = NuovaRichiesta(context, team, StatoRichiesta.Scaduta, Oggi.AddDays(1), Slot.Dalle6Alle12);
            var ritirata = NuovaRichiesta(context, team, StatoRichiesta.Ritirata, Oggi.AddDays(2), Slot.Dalle12Alle18);
            context.Richieste.AddRange(scaduta, ritirata);
            await context.SaveChangesAsync();

            await Servizio(context).Handle(new EliminaTeamCommand
            {
                TeamId = team.Id,
                Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6)
            });

            Assert.False(await context.Team.AnyAsync(t => t.Id == team.Id));
            Assert.Equal(team.Id, scaduta.TeamRichiedenteIdStorico);
            Assert.Equal("Team 3", scaduta.TeamRichiedenteNomeStorico);
            Assert.Equal(team.Id, ritirata.TeamRichiedenteIdStorico);
            Assert.Null(scaduta.TeamRichiedenteId);
            Assert.Null(ritirata.TeamRichiedenteId);
            Assert.Equal(StatoRichiesta.Scaduta, scaduta.Stato);
            Assert.Equal(StatoRichiesta.Ritirata, ritirata.Stato);

            var dto = await new RichiesteService(context).Query(new RichiestaQuery { RichiestaId = scaduta.Id });
            Assert.Equal(team.Id, dto.TeamRichiedenteIdStorico);
            Assert.Equal("Team 3", dto.TeamRichiedenteNomeStorico);
        }

        [Theory]
        [InlineData(StatoRichiesta.InAttesa)]
        [InlineData(StatoRichiesta.Accettata)]
        [InlineData(StatoRichiesta.Rifiutata)]
        public async Task Elimina_team_bloccato_da_richiesta_futura_ancora_modificabile(StatoRichiesta stato)
        {
            using var context = ContestoConSeed();
            var team = TeamSeed(context, "Team 3");
            context.Richieste.Add(NuovaRichiesta(context, team, stato, Oggi.AddDays(1), Slot.Dalle6Alle12));
            await context.SaveChangesAsync();

            await Assert.ThrowsAsync<InvalidOperationException>(() => Servizio(context).Handle(new EliminaTeamCommand
            {
                TeamId = team.Id,
                Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6)
            }));

            Assert.True(await context.Team.AnyAsync(t => t.Id == team.Id));
            Assert.All(await context.Dipendenti.Where(d => d.TeamId == team.Id).ToListAsync(), d => Assert.Equal(team.Id, d.TeamId));
        }

        [Fact]
        public async Task InAttesa_con_slot_iniziato_scade_come_nel_comando_esistente_e_non_blocca()
        {
            using var context = ContestoConSeed();
            var team = TeamSeed(context, "Team 3");
            var richiesta = NuovaRichiesta(context, team, StatoRichiesta.InAttesa, Oggi, Slot.Dalle0Alle6);
            context.Richieste.Add(richiesta);
            await context.SaveChangesAsync();

            await Servizio(context).Handle(new EliminaTeamCommand
            {
                TeamId = team.Id,
                Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6).AddMinutes(1)
            });

            Assert.Equal(StatoRichiesta.Scaduta, richiesta.Stato);
            Assert.Null(richiesta.TeamRichiedenteId);
            Assert.Equal(team.Id, richiesta.TeamRichiedenteIdStorico);
        }

        [Fact]
        public async Task Crea_e_annulla_team_ripristinando_il_capogruppo_senza_team()
        {
            using var context = ContestoConSeed();
            var leader = context.Dipendenti.Single(d => d.Utente.Cognome == "Pini");
            var crea = new CreaTeamCommand { Nome = "Team temporaneo", CapogruppoId = leader.Id };
            await Servizio(context).Handle(crea);

            await Servizio(context).Handle(new AnnullaOperazioneTeamCommand { Snapshot = crea.Ripristino });

            Assert.Null(leader.TeamId);
            Assert.False(await context.Team.AnyAsync(t => t.Id == crea.Ripristino.TeamId));
        }

        [Fact]
        public async Task Annulla_creazione_rifiutato_se_team_modificato_dopo_creazione()
        {
            using var context = ContestoConSeed();
            var leader = context.Dipendenti.Single(d => d.Utente.Cognome == "Pini");
            var servizio = Servizio(context);
            var crea = new CreaTeamCommand { Nome = "Team temporaneo", CapogruppoId = leader.Id };
            await servizio.Handle(crea);
            await servizio.Handle(new ModificaTeamCommand
            {
                TeamId = crea.Ripristino.TeamId,
                Nome = "Team cambiato",
                CapogruppoId = leader.Id
            });

            await Assert.ThrowsAsync<ConflittoUndoTeamException>(() => servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = crea.Ripristino }));

            Assert.Equal("Team cambiato", (await context.Team.SingleAsync(t => t.Id == crea.Ripristino.TeamId)).Nome);
            Assert.Equal(crea.Ripristino.TeamId, leader.TeamId);
        }

        [Fact]
        public async Task Annulla_modifica_ripristinando_nome_e_capogruppo()
        {
            using var context = ContestoConSeed();
            var team = TeamSeed(context, "Team 1");
            var leaderOriginale = team.CapogruppoId;
            var leaderNuovo = team.Membri.First(m => m.Id != leaderOriginale);
            var comando = new ModificaTeamCommand { TeamId = team.Id, Nome = "Nome temporaneo", CapogruppoId = leaderNuovo.Id };
            var servizio = Servizio(context);
            await servizio.Handle(comando);

            await servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = comando.Ripristino });

            var ripristinato = await context.Team.SingleAsync(t => t.Id == team.Id);
            Assert.Equal("Team 1", ripristinato.Nome);
            Assert.Equal(leaderOriginale, ripristinato.CapogruppoId);
        }

        [Fact]
        public async Task Annulla_modifica_rifiutato_senza_sovrascrivere_una_modifica_successiva()
        {
            using var context = ContestoConSeed();
            var team = TeamSeed(context, "Team 1");
            var leader = team.CapogruppoId;
            var servizio = Servizio(context);
            var prima = new ModificaTeamCommand { TeamId = team.Id, Nome = "Prima", CapogruppoId = leader };
            await servizio.Handle(prima);
            await servizio.Handle(new ModificaTeamCommand { TeamId = team.Id, Nome = "Seconda", CapogruppoId = leader });

            await Assert.ThrowsAsync<ConflittoUndoTeamException>(() => servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = prima.Ripristino }));

            Assert.Equal("Seconda", (await context.Team.SingleAsync(t => t.Id == team.Id)).Nome);
        }

        [Fact]
        public async Task Annulla_eliminazione_ripristina_team_membri_barca_slot_persone_e_richieste()
        {
            using var context = ContestoConSeed();
            var team = TeamSeed(context, "Team 3");
            var assegnazione = await context.AssegnazioniTeam.Include(a => a.Persone)
                .FirstAsync(a => a.TeamId == team.Id && a.Persone.Any());
            var persona = assegnazione.Persone.First();
            var richiesta = NuovaRichiesta(context, team, StatoRichiesta.Accettata, assegnazione.Data,
                assegnazione.Slot, persona);
            context.Richieste.Add(richiesta);
            await context.SaveChangesAsync();
            var membri = team.Membri.Select(m => m.Id).ToList();
            var istante = RichiesteTempo.InizioSlot(assegnazione.Data, assegnazione.Slot).AddMinutes(1);
            var comando = new EliminaTeamCommand { TeamId = team.Id, Istante = istante };
            var servizio = Servizio(context);
            await servizio.Handle(comando);

            Assert.Null(richiesta.TeamRichiedenteId);
            Assert.Null(richiesta.AssegnazionePersonaId);
            await servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = comando.Ripristino });

            var ripristinato = await context.Team.SingleAsync(t => t.Id == team.Id);
            Assert.Equal(team.Nome, ripristinato.Nome);
            Assert.Equal(team.CapogruppoId, ripristinato.CapogruppoId);
            Assert.All(await context.Dipendenti.Where(d => membri.Contains(d.Id)).ToListAsync(), d => Assert.Equal(team.Id, d.TeamId));
            Assert.True(await context.GestioniBarche.AnyAsync(g => g.TeamGestoreId == team.Id));
            var assegnazioneRipristinata = await context.AssegnazioniTeam.Include(a => a.Persone)
                .SingleAsync(a => a.Id == assegnazione.Id);
            Assert.Contains(assegnazioneRipristinata.Persone, p => p.Id == persona.Id && p.NonSvolto == persona.NonSvolto);
            Assert.Equal(team.Id, richiesta.TeamRichiedenteId);
            Assert.Equal(persona.Id, richiesta.AssegnazionePersonaId);
            Assert.Equal(persona.Id, richiesta.AssegnazionePersonaIdStorico);
            Assert.Equal(persona.DipendenteId, richiesta.AssegnazioneDipendenteIdStorico);
            Assert.Equal(team.Id, richiesta.TeamRichiedenteIdStorico);
            Assert.Equal(team.Nome, richiesta.TeamRichiedenteNomeStorico);
        }

        [Theory]
        [InlineData(StatoRichiesta.InAttesa, true)]
        [InlineData(StatoRichiesta.Accettata, true)]
        [InlineData(StatoRichiesta.Rifiutata, true)]
        [InlineData(StatoRichiesta.Scaduta, false)]
        [InlineData(StatoRichiesta.Ritirata, false)]
        public async Task Anteprima_e_comando_concordano_prima_e_all_inizio_dello_slot(StatoRichiesta stato, bool blocca)
        {
            using var context = ContestoConSeed();
            var team = TeamSeed(context, "Team 3");
            var richiesta = NuovaRichiesta(context, team, stato, Oggi, Slot.Dalle6Alle12);
            context.Richieste.Add(richiesta);
            await context.SaveChangesAsync();
            var servizio = Servizio(context);
            var inizio = RichiesteTempo.InizioSlot(richiesta.Data, richiesta.Slot);
            var prima = new ElencoTeamQuery { DataRiferimento = Oggi, Istante = inizio.AddTicks(-1) };
            var anteprima = (await servizio.Query(prima)).Single(t => t.Id == team.Id);
            Assert.Equal(blocca ? 1 : 0, anteprima.RichiesteBloccanti.Count);
            Assert.Equal(blocca ? 0 : 1, anteprima.NumeroRichiesteStoriche);
            if (blocca)
            {
                var riga = Assert.Single(anteprima.RichiesteBloccanti);
                Assert.Equal(new RichiestaBloccanteDTO(stato, richiesta.Data, richiesta.Slot), riga);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    servizio.Handle(new EliminaTeamCommand { TeamId = team.Id, Istante = prima.Istante }));
            }

            prima.Istante = inizio;
            Assert.Empty((await servizio.Query(prima)).Single(t => t.Id == team.Id).RichiesteBloccanti);
            await servizio.Handle(new EliminaTeamCommand { TeamId = team.Id, Istante = inizio });
            Assert.Equal(stato == StatoRichiesta.InAttesa ? StatoRichiesta.Scaduta : stato, richiesta.Stato);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Storico_legacy_sopravvive_al_distacco_e_a_un_nuovo_servizio(bool rimuoviSlot)
        {
            var options = Opzioni();
            await using var context = ContestoConSeed(options);
            var team = TeamSeed(context, "Team 3");
            var turno = await context.AssegnazioniTeam.Include(a => a.Persone)
                .FirstAsync(a => a.TeamId == team.Id && a.Persone.Any());
            var persona = turno.Persone.First();
            var richiesta = NuovaRichiesta(context, team, StatoRichiesta.Accettata, turno.Data, turno.Slot, persona);
            context.Richieste.Add(richiesta);
            await context.SaveChangesAsync();

            await using (var scrittura = new PortPlannerDbContext(options))
            {
                if (rimuoviSlot)
                {
                    await Pianificazione(scrittura).Handle(new RimuoviTeamCommand
                    {
                        BarcaId = turno.BarcaId, Data = turno.Data, Oggi = turno.Data,
                        Slot = turno.Slot, TeamAttualeId = team.Id
                    });
                }
                else
                {
                    var elimina = new EliminaTeamCommand
                    {
                        TeamId = team.Id,
                        Istante = RichiesteTempo.InizioSlot(turno.Data, turno.Slot)
                    };
                    await Servizio(scrittura).Handle(elimina);
                    var ora = DateTimeOffset.UtcNow;
                    var undo = new TeamUndoStore(() => ora);
                    var supervisore = Guid.NewGuid();
                    Assert.True(undo.ProvaRegistra(supervisore, elimina.Ripristino, out var token));
                    ora = ora.AddMilliseconds(TeamUndoStore.DurataTokenMillisecondi);
                    Assert.False(undo.ProvaAcquisisci(token, supervisore, out _));
                }
            }

            await using var lettura = new PortPlannerDbContext(options);
            var storico = await new RichiesteService(lettura).Query(new RichiestaQuery { RichiestaId = richiesta.Id });
            Assert.Null(storico.AssegnazionePersonaId);
            Assert.Equal(persona.Id, storico.AssegnazionePersonaIdStorico);
            Assert.Equal(persona.DipendenteId, storico.AssegnazioneDipendenteIdStorico);
            Assert.False(await lettura.AssegnazioniPersone.AnyAsync(p => p.Id == persona.Id));
        }

        [Theory]
        [InlineData("richiesta")]
        [InlineData("pianificazione")]
        [InlineData("undo")]
        [InlineData("stesso team")]
        public async Task Le_mutazioni_attendono_il_salvataggio_concorrente_sullo_stesso_store(string flusso)
        {
            var pausa = new PausaSalvataggio();
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).AddInterceptors(pausa).Options;
            await using var seed = ContestoConSeed(options);
            var team = TeamSeed(seed, "Team 3");
            var turno = await seed.AssegnazioniTeam.FirstAsync(a => a.TeamId == team.Id);
            var istante = RichiesteTempo.InizioSlot(Oggi.AddDays(10), Slot.Dalle0Alle6);
            var elimina = new EliminaTeamCommand { TeamId = team.Id, Istante = istante };
            var richiesta = NuovaRichiesta(seed, team, StatoRichiesta.InAttesa, Oggi.AddDays(11), Slot.Dalle6Alle12);
            if (flusso == "richiesta")
            {
                seed.Richieste.Add(richiesta);
                await seed.SaveChangesAsync();
            }
            if (flusso == "undo")
                await Servizio(seed).Handle(elimina);

            await using var db1 = new PortPlannerDbContext(options);
            await using var db2 = new PortPlannerDbContext(options);
            var team1 = Servizio(db1);
            var team2 = Servizio(db2);
            pausa.Attiva = true;
            Task primo = flusso switch
            {
                "richiesta" => new RichiesteService(db1).Handle(new RitiraRichiestaCommand
                    { RichiestaId = richiesta.Id, RichiedenteId = richiesta.RichiedenteId, Istante = istante }),
                "pianificazione" => Pianificazione(db1).Handle(new RimuoviTeamCommand
                    { BarcaId = turno.BarcaId, Data = turno.Data, Oggi = turno.Data, Slot = turno.Slot, TeamAttualeId = team.Id }),
                "undo" => team1.Handle(new CreaTeamCommand { Nome = "Altro team", CapogruppoId = team.CapogruppoId }),
                _ => team1.Handle(elimina)
            };
            Task secondo;
            try
            {
                await pausa.Arrivata.Task.WaitAsync(TimeSpan.FromSeconds(10));
                secondo = flusso switch
                {
                    "undo" => Assert.ThrowsAsync<ConflittoUndoTeamException>(() =>
                        team2.Handle(new AnnullaOperazioneTeamCommand { Snapshot = elimina.Ripristino })),
                    "stesso team" => Assert.ThrowsAsync<InvalidOperationException>(() =>
                        team2.Handle(new ModificaTeamCommand { TeamId = team.Id, Nome = "Modificato", CapogruppoId = team.CapogruppoId })),
                    _ => team2.Handle(elimina)
                };
                Assert.False(secondo.IsCompleted);
            }
            finally
            {
                pausa.Prosegui.TrySetResult();
            }
            await Task.WhenAll(primo, secondo).WaitAsync(TimeSpan.FromSeconds(10));

            await using var lettura = new PortPlannerDbContext(options);
            Assert.False(await lettura.Team.AnyAsync(t => t.Id == team.Id));
            Assert.False(await lettura.AssegnazioniTeam.AnyAsync(a => a.TeamId == team.Id));
            if (flusso == "richiesta")
            {
                var ritirata = await lettura.Richieste.SingleAsync(r => r.Id == richiesta.Id);
                Assert.Equal(StatoRichiesta.Ritirata, ritirata.Stato);
                Assert.Null(ritirata.TeamRichiedenteId);
            }
            if (flusso == "pianificazione")
                Assert.DoesNotContain(elimina.Ripristino.Assegnazioni, a => a.Id == turno.Id);
            if (flusso == "undo")
                Assert.True(await lettura.Team.AnyAsync(t => t.Nome == "Altro team" && t.CapogruppoId == team.CapogruppoId));
        }

        [Theory]
        [InlineData(EsitoErroreUndoTeam.StatoInvariato)]
        [InlineData(EsitoErroreUndoTeam.RipristinoApplicato)]
        [InlineData(EsitoErroreUndoTeam.Indeterminato)]
        public async Task Errore_undo_classificato_rileggendo_le_righe_dello_store(EsitoErroreUndoTeam atteso)
        {
            var guasto = new GuastoSalvataggio(atteso);
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).AddInterceptors(guasto).Options;
            await using var seed = ContestoConSeed(options);
            var team = TeamSeed(seed, "Team 3");
            var elimina = new EliminaTeamCommand
            {
                TeamId = team.Id, Istante = RichiesteTempo.InizioSlot(Oggi.AddDays(10), Slot.Dalle0Alle6)
            };
            await Servizio(seed).Handle(elimina);
            guasto.TeamDuplicatoId = TeamSeed(seed, "Team 2").Id;
            guasto.Attivo = true;

            await using var scrittura = new PortPlannerDbContext(options);
            var errore = await Assert.ThrowsAsync<ScritturaUndoTeamException>(() =>
                Servizio(scrittura).Handle(new AnnullaOperazioneTeamCommand { Snapshot = elimina.Ripristino }));
            Assert.Equal(atteso, errore.Esito);
            Assert.NotNull(errore.InnerException);

            await using var lettura = new PortPlannerDbContext(options);
            Assert.Equal(atteso != EsitoErroreUndoTeam.StatoInvariato, await lettura.Team.AnyAsync(t => t.Id == team.Id));
            var teamCapogruppo = await lettura.Dipendenti.Where(d => d.Id == team.CapogruppoId)
                .Select(d => d.TeamId).SingleAsync();
            Assert.Equal(atteso == EsitoErroreUndoTeam.RipristinoApplicato ? team.Id : (Guid?)null, teamCapogruppo);
            if (atteso == EsitoErroreUndoTeam.StatoInvariato)
            {
                guasto.Attivo = false;
                await Servizio(lettura).Handle(new AnnullaOperazioneTeamCommand { Snapshot = elimina.Ripristino });
                Assert.True(await lettura.Team.AnyAsync(t => t.Id == team.Id));
            }
        }

        private sealed class GuastoSalvataggio(EsitoErroreUndoTeam esito) : SaveChangesInterceptor
        {
            public bool Attivo { get; set; }
            public Guid TeamDuplicatoId { get; set; }

            public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            {
                if (Attivo && esito == EsitoErroreUndoTeam.StatoInvariato)
                    throw new DbUpdateException("Guasto prima della prima riga.");
                if (Attivo && esito == EsitoErroreUndoTeam.Indeterminato)
                    eventData.Context.Add(new Team { Id = TeamDuplicatoId, Nome = "Duplicato" });
                return ValueTask.FromResult(result);
            }

            public override ValueTask<int> SavedChangesAsync(
                SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
            {
                if (Attivo && esito == EsitoErroreUndoTeam.RipristinoApplicato)
                    throw new DbUpdateException("Guasto dopo il salvataggio.");
                return ValueTask.FromResult(result);
            }
        }

        [Fact]
        public async Task Undo_in_attesa_del_gate_vede_il_token_invalidato_dal_salvataggio()
        {
            var pausa = new PausaSalvataggio();
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).AddInterceptors(pausa).Options;
            await using var seed = ContestoConSeed(options);
            var team = TeamSeed(seed, "Team 3");
            var gate = new TeamMutationGate();
            var ora = DateTimeOffset.UtcNow;
            var store = new TeamUndoStore(() => ora);
            var proprietario = Guid.NewGuid();
            var prima = new ModificaTeamCommand { TeamId = team.Id, CapogruppoId = team.CapogruppoId, Nome = "B" };
            await new TeamService(seed, gate).Handle(prima);
            Assert.True(store.ProvaRegistra(proprietario, prima.Ripristino, out var vecchioToken));
            Assert.True(store.MillisecondiRimanenti(vecchioToken, proprietario) > 0);

            await using var modifiche = new PortPlannerDbContext(options);
            await using var undo = new PortPlannerDbContext(options);
            string ultimoToken = null;
            pausa.Attiva = true;
            var scrittura = new TeamService(modifiche, gate).Handle(
                new ModificaTeamCommand { TeamId = team.Id, CapogruppoId = team.CapogruppoId, Nome = "C" },
                snapshot => Assert.True(store.ProvaRegistra(proprietario, snapshot, out ultimoToken)));

            TeamUndoLease lease = null;
            var haAcquisito = false;
            Task<bool> annulla;
            try
            {
                await pausa.Arrivata.Task.WaitAsync(TimeSpan.FromSeconds(10));
                annulla = new TeamService(undo, gate).AnnullaConToken(
                    () =>
                    {
                        haAcquisito = true;
                        return store.ProvaAcquisisci(vecchioToken, proprietario, out lease) ? lease.Snapshot : null;
                    }, () => store.Completa(lease));
                Assert.False(annulla.IsCompleted);
                Assert.False(haAcquisito);
            }
            finally
            {
                pausa.Prosegui.TrySetResult();
            }
            await Task.WhenAll(scrittura, annulla).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(haAcquisito);
            Assert.False(await annulla);
            Assert.Null(lease);
            Assert.True(store.ProvaAcquisisci(ultimoToken, proprietario, out _));
            Assert.Equal("C", await undo.Team.Where(t => t.Id == team.Id).Select(t => t.Nome).SingleAsync());
        }

        [Fact]
        public async Task Registrazioni_ordinate_e_versione_rifiutano_uno_snapshot_gia_acquisito_dopo_ABA()
        {
            var options = Opzioni();
            await using var seed = ContestoConSeed(options);
            var team = TeamSeed(seed, "Team 3");
            var gate = new TeamMutationGate();
            var ora = DateTimeOffset.UtcNow;
            var store = new TeamUndoStore(() => ora);
            var proprietario = Guid.NewGuid();
            string primoToken = null, intermedioToken = null, ultimoToken = null;
            await new TeamService(seed, gate).Handle(
                new ModificaTeamCommand { TeamId = team.Id, CapogruppoId = team.CapogruppoId, Nome = "B" },
                s => Assert.True(store.ProvaRegistra(proprietario, s, out primoToken)));
            Assert.True(store.ProvaAcquisisci(primoToken, proprietario, out var vecchioLease));

            await using var intermedia = new PortPlannerDbContext(options);
            await using var ultima = new PortPlannerDbContext(options);
            Task<Team> seconda = null;
            var ordine = new List<string>();
            await new TeamService(intermedia, gate).Handle(
                new ModificaTeamCommand { TeamId = team.Id, CapogruppoId = team.CapogruppoId, Nome = "C" }, snapshot =>
                {
                    seconda = new TeamService(ultima, gate).Handle(
                        new ModificaTeamCommand { TeamId = team.Id, CapogruppoId = team.CapogruppoId, Nome = "B" }, s =>
                        {
                            ordine.Add(s.Dopo.Nome);
                            Assert.True(store.ProvaRegistra(proprietario, s, out ultimoToken));
                        });
                    Assert.False(seconda.IsCompleted);
                    ordine.Add(snapshot.Dopo.Nome);
                    Assert.True(store.ProvaRegistra(proprietario, snapshot, out intermedioToken));
                });
            await seconda.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(new[] { "C", "B" }, ordine);
            Assert.False(store.ProvaAcquisisci(primoToken, proprietario, out _));
            Assert.False(store.ProvaAcquisisci(intermedioToken, proprietario, out _));

            // Il contesto del primo salvataggio conserva ancora la versione B originaria.
            await Assert.ThrowsAsync<ConflittoUndoTeamException>(() =>
                new TeamService(seed, gate).Handle(new AnnullaOperazioneTeamCommand { Snapshot = vecchioLease.Snapshot }));
            await using var lettura = new PortPlannerDbContext(options);
            var servizio = new TeamService(lettura, gate);
            await Assert.ThrowsAsync<ConflittoUndoTeamException>(() =>
                servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = vecchioLease.Snapshot }));
            Assert.Equal("B", await lettura.Team.Where(t => t.Id == team.Id).Select(t => t.Nome).SingleAsync());
            Assert.True(store.ProvaAcquisisci(ultimoToken, proprietario, out var ultimoLease));
            await servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = ultimoLease.Snapshot });
            Assert.Equal("C", await lettura.Team.Where(t => t.Id == team.Id).Select(t => t.Nome).SingleAsync());
        }

        [Fact]
        public async Task Elimina_e_undo_conservano_lo_storico_legacy_con_assegnazione_assente()
        {
            var options = Opzioni();
            await using var seed = ContestoConSeed(options);
            var team = TeamSeed(seed, "Team 3");
            var altroTeam = TeamSeed(seed, "Team 4");
            var legacy = NuovaRichiesta(seed, team, StatoRichiesta.Accettata, Oggi, Slot.Dalle0Alle6);
            var conStorico = NuovaRichiesta(seed, team, StatoRichiesta.Accettata, Oggi, Slot.Dalle0Alle6);
            var estranea = NuovaRichiesta(seed, altroTeam, StatoRichiesta.Accettata, Oggi, Slot.Dalle0Alle6);
            var idMancante = Guid.NewGuid();
            var idEstraneo = Guid.NewGuid();
            var idGiaStorico = Guid.NewGuid();
            legacy.AssegnazionePersonaId = idMancante;
            conStorico.AssegnazionePersonaId = Guid.NewGuid();
            conStorico.AssegnazionePersonaIdStorico = idGiaStorico;
            conStorico.AssegnazioneDipendenteIdStorico = conStorico.Dipendente.Id;
            estranea.AssegnazionePersonaId = idEstraneo;
            seed.Richieste.AddRange(legacy, conStorico, estranea);
            await seed.SaveChangesAsync();

            var elimina = new EliminaTeamCommand { TeamId = team.Id, Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6) };
            await using (var db = new PortPlannerDbContext(options))
                await Servizio(db).Handle(elimina);
            await using (var db = new PortPlannerDbContext(options))
            {
                await Servizio(db).Handle(new AnnullaOperazioneTeamCommand { Snapshot = elimina.Ripristino });
                var ripristinata = await db.Richieste.AsNoTracking().SingleAsync(r => r.Id == legacy.Id);
                Assert.Equal(team.Id, ripristinata.TeamRichiedenteId);
                Assert.Null(ripristinata.AssegnazionePersonaId);
                Assert.Equal(idMancante, ripristinata.AssegnazionePersonaIdStorico);
            }
            // Un nuovo distacco mantiene lo stesso storico.
            await using (var db = new PortPlannerDbContext(options))
                await Servizio(db).Handle(elimina);

            await using var lettura = new PortPlannerDbContext(options);
            var riga = await lettura.Richieste.SingleAsync(r => r.Id == legacy.Id);
            Assert.Null(riga.AssegnazionePersonaId);
            Assert.Equal(idMancante, riga.AssegnazionePersonaIdStorico);
            Assert.Null(riga.AssegnazioneDipendenteIdStorico);
            var storico = await lettura.Richieste.SingleAsync(r => r.Id == conStorico.Id);
            Assert.Equal(idGiaStorico, storico.AssegnazionePersonaIdStorico);
            Assert.Equal(conStorico.DipendenteId, storico.AssegnazioneDipendenteIdStorico);
            Assert.Null(storico.AssegnazionePersonaId);
            var altra = await lettura.Richieste.SingleAsync(r => r.Id == estranea.Id);
            Assert.Equal(idEstraneo, altra.AssegnazionePersonaId);
            Assert.Equal(altroTeam.Id, altra.TeamRichiedenteId);
            Assert.Null(altra.AssegnazionePersonaIdStorico);
        }

        [Theory]
        [InlineData("intatto", true)]
        [InlineData("assegnato e liberato", false)]
        [InlineData("altro slot della stessa barca e giorno", true)]
        [InlineData("occupato", false)]
        [InlineData("bloccato e sbloccato", false)]
        [InlineData("ripristino solo del blocco", false)]
        public async Task Undo_eliminazione_controlla_le_mutazioni_dei_soli_slot_coinvolti(string scenario, bool ripristina)
        {
            var options = Opzioni();
            await using var seed = ContestoConSeed(options);
            var teamId = TeamSeed(seed, "Team 3").Id;
            var altroTeamId = TeamSeed(seed, "Team 1").Id;
            var barcaId = await seed.Barche.Where(b => b.Nome == "Barca A").Select(b => b.Id).SingleAsync();
            var data = Oggi.AddDays(1);
            const Slot slot = Slot.Dalle12Alle18;
            var originale = await seed.AssegnazioniTeam.SingleAsync(a => a.BarcaId == barcaId
                && a.Data == data && a.Slot == slot && a.TeamId == teamId);
            var gate = new TeamMutationGate();
            var ora = DateTimeOffset.UtcNow;
            var store = new TeamUndoStore(() => ora);
            var supervisore = Guid.NewGuid();
            var elimina = new EliminaTeamCommand { TeamId = teamId, Istante = ora };
            string token = null;
            await new TeamService(seed, gate).Handle(elimina,
                snapshot => Assert.True(store.ProvaRegistra(supervisore, snapshot, out token)));

            await using (var dbPiano = new PortPlannerDbContext(options))
            {
                var piano = Pianificazione(dbPiano, gate);
                if (scenario is "assegnato e liberato" or "occupato")
                {
                    await piano.Handle(new AssegnaTeamCommand
                    {
                        BarcaId = barcaId, Data = data, Slot = slot, Oggi = Oggi, TeamId = altroTeamId
                    });
                    if (scenario == "assegnato e liberato")
                        await piano.Handle(new RimuoviTeamCommand
                        {
                            BarcaId = barcaId, Data = data, Slot = slot, Oggi = Oggi, TeamAttualeId = altroTeamId
                        });
                }
                else if (scenario == "altro slot della stessa barca e giorno")
                {
                    await piano.Handle(new SbloccaSlotCommand
                    {
                        BarcaId = barcaId, Data = data, Slot = Slot.Dalle0Alle6, Oggi = Oggi
                    });
                }
                else if (scenario == "bloccato e sbloccato")
                {
                    await piano.Handle(new BloccaSlotCommand { BarcaId = barcaId, Data = data, Slot = slot, Oggi = Oggi });
                    await piano.Handle(new SbloccaSlotCommand { BarcaId = barcaId, Data = data, Slot = slot, Oggi = Oggi });
                }
                else if (scenario == "ripristino solo del blocco")
                {
                    await piano.Handle(new RipristinaSlotCommand
                    {
                        BarcaId = barcaId, Data = data, Slot = slot, Oggi = Oggi, NonLavorativo = true
                    });
                }
            }

            await using var dbUndo = new PortPlannerDbContext(options);
            var servizio = new TeamService(dbUndo, gate);
            TeamUndoLease lease = null;
            Task<bool> Annulla() => servizio.AnnullaConToken(
                () => store.ProvaAcquisisci(token, supervisore, out lease) ? lease.Snapshot : null,
                () => store.Completa(lease));
            if (ripristina)
                Assert.True(await Annulla());
            else
                await Assert.ThrowsAsync<ConflittoUndoTeamException>(Annulla);

            await using var lettura = new PortPlannerDbContext(options);
            Assert.Equal(ripristina, await lettura.Team.AnyAsync(t => t.Id == teamId));
            var turno = await lettura.AssegnazioniTeam.SingleOrDefaultAsync(a => a.BarcaId == barcaId && a.Data == data && a.Slot == slot);
            if (ripristina)
                Assert.Equal(originale.Id, turno.Id);
            else if (scenario == "occupato")
                Assert.Equal(altroTeamId, turno.TeamId);
            else
                Assert.Null(turno);
        }

        [Fact]
        public async Task Undo_in_attesa_della_pianificazione_vede_la_versione_salvata_sullo_stesso_gate()
        {
            var pausa = new PausaSalvataggio();
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).AddInterceptors(pausa).Options;
            await using var seed = ContestoConSeed(options);
            var teamId = TeamSeed(seed, "Team 3").Id;
            var altroTeamId = TeamSeed(seed, "Team 1").Id;
            var turno = await seed.AssegnazioniTeam.FirstAsync(a => a.TeamId == teamId);
            var gate = new TeamMutationGate();
            var ora = DateTimeOffset.UtcNow;
            var store = new TeamUndoStore(() => ora);
            var supervisore = Guid.NewGuid();
            string token = null;
            await new TeamService(seed, gate).Handle(new EliminaTeamCommand { TeamId = teamId, Istante = ora },
                snapshot => Assert.True(store.ProvaRegistra(supervisore, snapshot, out token)));

            await using var dbPiano = new PortPlannerDbContext(options);
            await using var dbUndo = new PortPlannerDbContext(options);
            pausa.Attiva = true;
            var pianifica = Pianificazione(dbPiano, gate).Handle(new AssegnaTeamCommand
            {
                BarcaId = turno.BarcaId, Data = turno.Data, Slot = turno.Slot, Oggi = turno.Data, TeamId = altroTeamId
            });
            TeamUndoLease lease = null;
            Task<ConflittoUndoTeamException> annulla;
            try
            {
                await pausa.Arrivata.Task.WaitAsync(TimeSpan.FromSeconds(10));
                annulla = Assert.ThrowsAsync<ConflittoUndoTeamException>(() => new TeamService(dbUndo, gate).AnnullaConToken(
                    () => store.ProvaAcquisisci(token, supervisore, out lease) ? lease.Snapshot : null,
                    () => store.Completa(lease)));
                Assert.False(annulla.IsCompleted);
                Assert.Null(lease);
            }
            finally
            {
                pausa.Prosegui.TrySetResult();
            }
            await Task.WhenAll(pianifica, annulla).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Contains("slot è stato modificato", (await annulla).Message);
            await using var lettura = new PortPlannerDbContext(options);
            Assert.False(await lettura.Team.AnyAsync(t => t.Id == teamId));
            Assert.Equal(altroTeamId, await lettura.AssegnazioniTeam
                .Where(a => a.BarcaId == turno.BarcaId && a.Data == turno.Data && a.Slot == turno.Slot)
                .Select(a => a.TeamId).SingleAsync());
        }

        [Theory]
        [InlineData("prima della scrittura", true)]
        [InlineData("slot estraneo", true)]
        [InlineData("scrittura parziale", false)]
        [InlineData("indeterminato", false)]
        [InlineData("riuscito", false)]
        [InlineData("senza effetti", true)]
        [InlineData("ABA", false)]
        public async Task La_versione_riflette_lo_stato_persistito_prima_di_usare_il_token(string scenario, bool undoRiesce)
        {
            var guasto = new GuastoAssegnazione(scenario);
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).AddInterceptors(guasto).Options;
            guasto.Opzioni = options;
            await using var seed = ContestoConSeed(options);
            var teamId = TeamSeed(seed, "Team 3").Id;
            var altroTeamId = TeamSeed(seed, "Team 1").Id;
            var barcaId = await seed.Barche.Where(b => b.Nome == "Barca A").Select(b => b.Id).SingleAsync();
            var data = Oggi.AddDays(1);
            const Slot slot = Slot.Dalle12Alle18;
            var originale = await seed.AssegnazioniTeam.SingleAsync(a => a.BarcaId == barcaId && a.Data == data && a.Slot == slot);
            Assert.Equal(teamId, originale.TeamId);
            var gate = new TeamMutationGate();
            var ora = DateTimeOffset.UtcNow;
            var store = new TeamUndoStore(() => ora);
            var supervisore = Guid.NewGuid();
            var elimina = new EliminaTeamCommand { TeamId = teamId, Istante = ora };
            string token = null;
            await new TeamService(seed, gate).Handle(elimina,
                snapshot => Assert.True(store.ProvaRegistra(supervisore, snapshot, out token)));
            var versioneEliminazione = elimina.Ripristino.Assegnazioni.Single(a => a.Id == originale.Id).VersioneDopoEliminazione;
            Assert.True(versioneEliminazione > 0);

            await using var dbPiano = new PortPlannerDbContext(options);
            var piano = Pianificazione(dbPiano, gate);
            var prima = await LeggiDatiPianificazione(options);
            if (scenario == "senza effetti")
            {
                await piano.Handle(new RipristinaSlotCommand { BarcaId = barcaId, Data = data, Slot = slot, Oggi = Oggi });
            }
            else
            {
                var assegna = new AssegnaTeamCommand
                {
                    BarcaId = barcaId, Data = data, Oggi = Oggi, TeamId = altroTeamId,
                    Slot = scenario == "slot estraneo" ? Slot.Dalle0Alle6 : slot
                };
                if (scenario is "prima della scrittura" or "slot estraneo" or "scrittura parziale" or "indeterminato")
                {
                    guasto.Attivo = true;
                    await Assert.ThrowsAsync<DbUpdateException>(() => piano.Handle(assegna));
                    Assert.Equal(scenario == "indeterminato", guasto.VerificaFallita);
                }
                else
                {
                    await piano.Handle(assegna);
                    if (scenario == "ABA")
                        await piano.Handle(new RimuoviTeamCommand
                        {
                            BarcaId = barcaId, Data = data, Slot = slot, Oggi = Oggi, TeamAttualeId = altroTeamId
                        });
                }
            }

            var dopo = await LeggiDatiPianificazione(options);
            if (scenario == "scrittura parziale")
            {
                Assert.Single(dopo.Turni.Except(prima.Turni));
                Assert.Equal(prima.Persone, dopo.Persone);
            }
            else if (scenario == "riuscito")
            {
                Assert.NotEqual(prima.Turni, dopo.Turni);
                Assert.NotEqual(prima.Persone, dopo.Persone);
            }
            else
            {
                Assert.Equal(prima.Turni, dopo.Turni);
                Assert.Equal(prima.Persone, dopo.Persone);
            }
            Assert.Equal(prima.Blocchi, dopo.Blocchi);
            Assert.Equal(prima.Membri, dopo.Membri);

            await using var dbUndo = new PortPlannerDbContext(options);
            var servizio = new TeamService(dbUndo, gate);
            TeamUndoLease lease = null;
            Task<bool> Annulla() => servizio.AnnullaConToken(
                () => store.ProvaAcquisisci(token, supervisore, out lease) ? lease.Snapshot : null,
                () => store.Completa(lease));
            if (undoRiesce)
                Assert.True(await Annulla());
            else
                Assert.Contains("slot è stato modificato", (await Assert.ThrowsAsync<ConflittoUndoTeamException>(Annulla)).Message);

            await using var lettura = new PortPlannerDbContext(options);
            Assert.Equal(undoRiesce, await lettura.Team.AnyAsync(t => t.Id == teamId));
            var turno = await lettura.AssegnazioniTeam.AsNoTracking().SingleOrDefaultAsync(a =>
                a.BarcaId == barcaId && a.Data == data && a.Slot == slot);
            if (undoRiesce)
                Assert.Equal(originale.Id, turno.Id);
            else if (scenario is "scrittura parziale" or "riuscito")
                Assert.Equal(altroTeamId, turno.TeamId);
            else
                Assert.Null(turno);
        }

        private static async Task<(object[] Turni, object[] Persone, object[] Blocchi, object[] Membri)> LeggiDatiPianificazione(
            DbContextOptions<PortPlannerDbContext> options)
        {
            await using var db = new PortPlannerDbContext(options);
            var turni = await db.AssegnazioniTeam.AsNoTracking().OrderBy(a => a.Id)
                .Select(a => new { a.Id, a.TeamId, a.BarcaId, a.Data, a.Slot, a.Origine }).ToArrayAsync();
            var persone = await db.AssegnazioniPersone.AsNoTracking().OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.AssegnazioneTeamId, p.DipendenteId, p.Ruolo, p.NonSvolto }).ToArrayAsync();
            var blocchi = await db.SlotNonLavorativi.AsNoTracking().OrderBy(s => s.BarcaId).ThenBy(s => s.Data).ThenBy(s => s.Slot)
                .Select(s => new { s.BarcaId, s.Data, s.Slot }).ToArrayAsync();
            var membri = await db.Dipendenti.AsNoTracking().OrderBy(d => d.Id).Select(d => new { d.Id, d.TeamId }).ToArrayAsync();
            return (turni, persone, blocchi, membri);
        }

        private sealed class GuastoAssegnazione(string scenario) : SaveChangesInterceptor, IQueryExpressionInterceptor
        {
            private bool _fallisciLettura;
            private Guid _idContestoScrittura;
            public DbContextOptions<PortPlannerDbContext> Opzioni { get; set; }
            public bool Attivo { get; set; }
            public bool VerificaFallita { get; private set; }

            public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            {
                if (!Attivo)
                    return result;

                Attivo = false;
                if (scenario == "scrittura parziale")
                {
                    var nuovo = eventData.Context.ChangeTracker.Entries<AssegnazioneTeam>()
                        .Single(e => e.State == EntityState.Added).Entity;
                    await using var parziale = new PortPlannerDbContext(Opzioni);
                    // Il provider di prova applica il turno, poi simula il guasto prima di scrivere le persone.
                    parziale.AssegnazioniTeam.Add(new AssegnazioneTeam
                    {
                        Id = nuovo.Id, TeamId = nuovo.TeamId, BarcaId = nuovo.BarcaId,
                        Data = nuovo.Data, Slot = nuovo.Slot, Origine = nuovo.Origine
                    });
                    await parziale.SaveChangesAsync(cancellationToken);
                }
                if (scenario == "indeterminato")
                {
                    // Forza la ricompilazione della query di verifica anche se il piano era in cache.
                    ((MemoryCache)eventData.Context.GetService<IMemoryCache>()).Compact(1);
                    _idContestoScrittura = eventData.Context.ContextId.InstanceId;
                    _fallisciLettura = true;
                }
                throw new DbUpdateException("Guasto di persistenza simulato.");
            }

            public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData)
            {
                if (_fallisciLettura)
                {
                    _fallisciLettura = false;
                    VerificaFallita = eventData.Context.ContextId.InstanceId != _idContestoScrittura;
                    throw new InvalidOperationException("Lettura dello store non disponibile.");
                }
                return queryExpression;
            }
        }

        private sealed class PausaSalvataggio : SaveChangesInterceptor
        {
            public bool Attiva { get; set; }
            public TaskCompletionSource Arrivata { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource Prosegui { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            {
                if (Attiva)
                {
                    Attiva = false;
                    Arrivata.SetResult();
                    await Prosegui.Task.WaitAsync(cancellationToken);
                }
                return result;
            }
        }

        [Fact]
        public async Task Undo_rifiuta_una_persona_ora_occupata_su_un_altra_barca_nello_stesso_slot()
        {
            var options = Opzioni();
            await using var seed = ContestoConSeed(options);
            var team = TeamSeed(seed, "Team 3");
            var turno = await seed.AssegnazioniTeam.Include(a => a.Persone)
                .FirstAsync(a => a.TeamId == team.Id && a.Persone.Any());
            var dipendenteId = turno.Persone.First().DipendenteId;
            var elimina = new EliminaTeamCommand
            {
                TeamId = team.Id, Istante = RichiesteTempo.InizioSlot(Oggi.AddDays(30), Slot.Dalle0Alle6)
            };
            await Servizio(seed).Handle(elimina);
            var barca = await seed.Barche.FirstAsync(b => b.Id != turno.BarcaId);
            var altroTeam = TeamSeed(seed, "Team 2");
            seed.AssegnazioniTeam.Add(new AssegnazioneTeam
            {
                BarcaId = barca.Id, TeamId = altroTeam.Id, Data = turno.Data, Slot = turno.Slot,
                Persone = new List<AssegnazionePersona> { new() { DipendenteId = dipendenteId, Ruolo = Ruolo.Operaio } }
            });
            await seed.SaveChangesAsync();

            await using var undo = new PortPlannerDbContext(options);
            await Assert.ThrowsAsync<ConflittoUndoTeamException>(() =>
                Servizio(undo).Handle(new AnnullaOperazioneTeamCommand { Snapshot = elimina.Ripristino }));
            Assert.False(await undo.Team.AnyAsync(t => t.Id == team.Id));
            Assert.True(await undo.AssegnazioniPersone.AnyAsync(p => p.DipendenteId == dipendenteId
                && p.AssegnazioneTeam.BarcaId == barca.Id && p.AssegnazioneTeam.Data == turno.Data
                && p.AssegnazioneTeam.Slot == turno.Slot));
        }

        [Fact]
        public async Task Annulla_eliminazione_conflittuale_non_ripristina_parzialmente()
        {
            using var context = ContestoConSeed();
            var team = TeamSeed(context, "Team 3");
            var leader = team.CapogruppoId;
            var comando = new EliminaTeamCommand
            {
                TeamId = team.Id,
                Istante = RichiesteTempo.InizioSlot(Oggi.AddDays(10), Slot.Dalle0Alle6)
            };
            var servizio = Servizio(context);
            await servizio.Handle(comando);
            var secondoTeam = await servizio.Handle(new CreaTeamCommand { Nome = "Altro team", CapogruppoId = leader });

            await Assert.ThrowsAsync<ConflittoUndoTeamException>(() => servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = comando.Ripristino }));

            Assert.False(await context.Team.AnyAsync(t => t.Id == team.Id));
            Assert.True(await context.Team.AnyAsync(t => t.Id == secondoTeam.Id));
            Assert.Equal(secondoTeam.Id, (await context.Dipendenti.SingleAsync(d => d.Id == leader)).TeamId);
            Assert.Empty(await context.AssegnazioniTeam.Where(a => a.TeamId == team.Id).ToListAsync());
            Assert.DoesNotContain(await context.GestioniBarche.ToListAsync(), g => g.TeamGestoreId == team.Id);
        }
    }
}
