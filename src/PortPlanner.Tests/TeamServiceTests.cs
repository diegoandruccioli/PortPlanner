using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Richieste;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Tests
{
    public class TeamServiceTests
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);

        private static PortPlannerDbContext ContestoConSeed()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            var context = new PortPlannerDbContext(options);
            DataGenerator.Initialize(context, Oggi);
            return context;
        }

        private static TeamService Servizio(PortPlannerDbContext context) => new(context);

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
                Ruolo = Ruolo.Operaio,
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

            Assert.Equal(team2.NumeroMembri, team2.NumeroOperai);
            Assert.Contains(team2.Membri, m => m.Ruoli.Contains(Ruolo.Gruista) && m.Ruoli.Contains(Ruolo.Operaio));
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

            await Assert.ThrowsAsync<InvalidOperationException>(() => servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = crea.Ripristino }));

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

            await Assert.ThrowsAsync<InvalidOperationException>(() => servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = prima.Ripristino }));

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
            Assert.Equal(team.Id, richiesta.TeamRichiedenteIdStorico);
            Assert.Equal(team.Nome, richiesta.TeamRichiedenteNomeStorico);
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

            await Assert.ThrowsAsync<InvalidOperationException>(() => servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = comando.Ripristino }));

            Assert.False(await context.Team.AnyAsync(t => t.Id == team.Id));
            Assert.True(await context.Team.AnyAsync(t => t.Id == secondoTeam.Id));
            Assert.Equal(secondoTeam.Id, (await context.Dipendenti.SingleAsync(d => d.Id == leader)).TeamId);
            Assert.Empty(await context.AssegnazioniTeam.Where(a => a.TeamId == team.Id).ToListAsync());
            Assert.DoesNotContain(await context.GestioniBarche.ToListAsync(), g => g.TeamGestoreId == team.Id);
        }
    }
}
