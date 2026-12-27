using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;

namespace PortPlanner.Tests
{
    public class ScrittureCondiviseTests
    {
        private static readonly DateOnly Data = new(2026, 12, 1);
        private static readonly DateTimeOffset PrimaDelloSlot = RichiesteTempo.InizioSlot(Data, Slot.Dalle6Alle12).AddHours(-1);

        private static Richiesta NuovaRichiesta(Guid teamId, Guid dipendenteId, StatoRichiesta stato) => new()
        {
            Id = Guid.NewGuid(),
            TeamRichiedenteId = teamId,
            TeamRichiedenteIdStorico = teamId,
            TeamRichiedenteNomeStorico = "Team",
            DipendenteId = dipendenteId,
            RichiedenteId = Guid.NewGuid(),
            DestinatarioId = Guid.NewGuid(),
            BarcaId = Guid.NewGuid(),
            Data = Data,
            Slot = Slot.Dalle6Alle12,
            Stato = stato
        };

        [Fact]
        public async Task Scollega_assegnazioni_conserva_storico_senza_salvare()
        {
            var opzioni = ContestoDiTest.Opzioni();
            using var db = ContestoDiTest.Apri(opzioni);
            var persona = new AssegnazionePersona { Id = Guid.NewGuid(), DipendenteId = Guid.NewGuid() };
            var richiesta = NuovaRichiesta(Guid.NewGuid(), persona.DipendenteId, StatoRichiesta.Accettata);
            richiesta.AssegnazionePersonaId = persona.Id;
            db.Richieste.Add(richiesta);
            await db.SaveChangesAsync();

            await Richiesta.ScollegaDaAssegnazioni(db, new[] { persona });

            Assert.Null(richiesta.AssegnazionePersonaId);
            Assert.Equal(persona.Id, richiesta.AssegnazionePersonaIdStorico);
            Assert.Equal(persona.DipendenteId, richiesta.AssegnazioneDipendenteIdStorico);
            using var verifica = ContestoDiTest.Apri(opzioni);
            Assert.Equal(persona.Id, (await verifica.Richieste.SingleAsync()).AssegnazionePersonaId);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Annulla_slot_rispetta_salva_e_scollega_accettate(bool salva)
        {
            var opzioni = ContestoDiTest.Opzioni();
            using var db = ContestoDiTest.Apri(opzioni);
            var teamId = Guid.NewGuid();
            var dipendenteId = Guid.NewGuid();
            var persona = new AssegnazionePersona { Id = Guid.NewGuid(), DipendenteId = dipendenteId };
            var pendente = NuovaRichiesta(teamId, dipendenteId, StatoRichiesta.InAttesa);
            var accettata = NuovaRichiesta(teamId, dipendenteId, StatoRichiesta.Accettata);
            accettata.BarcaId = pendente.BarcaId;
            accettata.AssegnazionePersonaId = persona.Id;
            db.AssegnazioniPersone.Add(persona);
            db.Richieste.AddRange(pendente, accettata);
            await db.SaveChangesAsync();

            var ids = await Richiesta.AnnullaPerSlot(db, new AnnullaRichiesteSlotCommand
            {
                BarcaId = pendente.BarcaId, Data = Data, Slot = pendente.Slot, TeamRichiedenteId = teamId
            }, salva);

            Assert.Equal(2, ids.Count);
            Assert.Contains(pendente.Id, ids);
            Assert.Contains(accettata.Id, ids);
            Assert.Equal(StatoRichiesta.Annullata, pendente.Stato);
            Assert.Null(accettata.AssegnazionePersonaId);
            Assert.Equal(persona.Id, accettata.AssegnazionePersonaIdStorico);
            Assert.Equal(dipendenteId, accettata.AssegnazioneDipendenteIdStorico);
            using var verifica = ContestoDiTest.Apri(opzioni);
            var salvata = await verifica.Richieste.SingleAsync(r => r.Id == pendente.Id);
            Assert.Equal(salva ? StatoRichiesta.Annullata : StatoRichiesta.InAttesa, salvata.Stato);
        }

        [Fact]
        public async Task Ripristina_slot_riapre_la_richiesta_e_salva()
        {
            var opzioni = ContestoDiTest.Opzioni();
            using var db = ContestoDiTest.Apri(opzioni);
            var team = new Team { Id = Guid.NewGuid(), Nome = "Team" };
            var richiesta = NuovaRichiesta(team.Id, Guid.NewGuid(), StatoRichiesta.Annullata);
            db.Team.Add(team);
            db.Richieste.Add(richiesta);
            await db.SaveChangesAsync();

            var ids = await Richiesta.RipristinaPerSlot(db, new RipristinaRichiesteSlotCommand
            {
                RichiestaIds = new() { richiesta.Id }, Istante = PrimaDelloSlot
            }, null);

            Assert.Equal(new[] { richiesta.Id }, ids);
            using var verifica = ContestoDiTest.Apri(opzioni);
            Assert.Equal(StatoRichiesta.InAttesa, (await verifica.Richieste.SingleAsync()).Stato);
        }

        [Fact]
        public async Task Ripristina_slot_con_turno_nuovo_rimanda_il_salvataggio()
        {
            var opzioni = ContestoDiTest.Opzioni();
            using var db = ContestoDiTest.Apri(opzioni);
            var team = new Team { Id = Guid.NewGuid(), Nome = "Team" };
            var richiesta = NuovaRichiesta(team.Id, Guid.NewGuid(), StatoRichiesta.Accettata);
            db.Team.Add(team);
            db.Richieste.Add(richiesta);
            await db.SaveChangesAsync();
            var persona = new AssegnazionePersona { Id = Guid.NewGuid(), DipendenteId = richiesta.DipendenteId.Value };
            var turno = new AssegnazioneTeam { Persone = new List<AssegnazionePersona> { persona } };

            var ids = await Richiesta.RipristinaPerSlot(db, new RipristinaRichiesteSlotCommand
            {
                RichiestaIds = new() { richiesta.Id }, Istante = PrimaDelloSlot
            }, turno);

            Assert.Equal(new[] { richiesta.Id }, ids);
            Assert.Equal(persona.Id, richiesta.AssegnazionePersonaId);
            using var verifica = ContestoDiTest.Apri(opzioni);
            Assert.Null((await verifica.Richieste.SingleAsync()).AssegnazionePersonaId);
        }

        [Fact]
        public async Task Richieste_del_lavoratore_include_tutti_i_ruoli_e_non_altri()
        {
            using var db = ContestoDiTest.Vuoto();
            var dipendenteId = Guid.NewGuid();
            var utenteId = Guid.NewGuid();
            var richieste = Enumerable.Range(0, 5)
                .Select(_ => NuovaRichiesta(Guid.NewGuid(), Guid.NewGuid(), StatoRichiesta.InAttesa)).ToArray();
            richieste[0].DipendenteId = dipendenteId;
            richieste[1].RichiedenteId = utenteId;
            richieste[2].DestinatarioId = utenteId;
            richieste[3].DecisoreId = utenteId;
            db.Richieste.AddRange(richieste);
            await db.SaveChangesAsync();

            var trovate = await Richiesta.RichiesteDelLavoratore(db, dipendenteId, utenteId).ToListAsync();

            Assert.Equal(richieste.Take(4).Select(r => r.Id).OrderBy(id => id), trovate.Select(r => r.Id).OrderBy(id => id));
        }

        [Fact]
        public async Task Scollega_lavoratore_annulla_e_preserva_identita_storica()
        {
            using var db = ContestoDiTest.Vuoto();
            var dipendenteId = Guid.NewGuid();
            var utenteId = Guid.NewGuid();
            var richiesta = NuovaRichiesta(Guid.NewGuid(), dipendenteId, StatoRichiesta.InAttesa);
            richiesta.RichiedenteId = richiesta.DestinatarioId = richiesta.DecisoreId = utenteId;
            db.Richieste.Add(richiesta);
            await db.SaveChangesAsync();

            Richiesta.ScollegaLavoratore(richiesta, dipendenteId, utenteId);

            Assert.Equal(StatoRichiesta.Annullata, richiesta.Stato);
            Assert.Equal(dipendenteId, richiesta.DipendenteIdStorico);
            Assert.Null(richiesta.DipendenteId);
            Assert.Null(richiesta.RichiedenteId);
            Assert.Null(richiesta.DestinatarioId);
            Assert.Null(richiesta.DecisoreId);
        }

        [Fact]
        public async Task Da_annullare_esclude_decisore_e_richieste_non_pendenti()
        {
            using var db = ContestoDiTest.Vuoto();
            var dipendenteId = Guid.NewGuid();
            var utenteId = Guid.NewGuid();
            var richiesta = NuovaRichiesta(Guid.NewGuid(), dipendenteId, StatoRichiesta.InAttesa);
            db.Richieste.Add(richiesta);
            await db.SaveChangesAsync();

            Assert.True(Richiesta.DaAnnullarePerEliminazione(richiesta, dipendenteId, utenteId));
            richiesta.DipendenteId = Guid.NewGuid();
            richiesta.DecisoreId = utenteId;
            Assert.False(Richiesta.DaAnnullarePerEliminazione(richiesta, dipendenteId, utenteId));
            richiesta.RichiedenteId = utenteId;
            richiesta.Stato = StatoRichiesta.Accettata;
            Assert.False(Richiesta.DaAnnullarePerEliminazione(richiesta, dipendenteId, utenteId));
        }

        [Fact]
        public async Task Archivia_team_salva_e_notifica_dopo_le_modifiche()
        {
            using var db = ContestoDiTest.ConSeed();
            var team = await db.Team.Include(t => t.Membri).SingleAsync(t => t.Nome == "Team 3");
            var membri = team.Membri.Select(m => m.Id).ToArray();
            var istante = RichiesteTempo.InizioSlot(ContestoDiTest.Oggi, Slot.Dalle0Alle6);
            var comando = new EliminaTeamCommand { TeamId = team.Id, Istante = istante };
            var gate = new TeamMutationGate();
            TeamUndoSnapshot pubblicato = null;
            using var accesso = await gate.EntraAsync();

            var nome = await TeamService.ArchiviaTeam(db, gate, team, comando, snapshot =>
            {
                Assert.Equal(istante, team.DataArchiviazione);
                Assert.Equal(EntityState.Unchanged, db.Entry(team).State);
                pubblicato = snapshot;
            });

            Assert.Equal("Team 3", nome);
            Assert.Same(comando.Ripristino, pubblicato);
            Assert.Equal(istante, team.DataArchiviazione);
            Assert.All(await db.Dipendenti.Where(d => membri.Contains(d.Id)).ToListAsync(), d => Assert.Null(d.TeamId));
            Assert.Empty(await db.AssegnazioniTeam.Where(a => a.TeamId == team.Id && a.Data > ContestoDiTest.Oggi).ToListAsync());
        }
    }
}
