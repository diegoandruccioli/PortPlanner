using Microsoft.EntityFrameworkCore;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Infrastructure;

namespace PortPlanner.Tests
{
    public class TeamCapogruppoTests
    {
        [Fact]
        public async Task I_dati_del_team_riusano_ruoli_patenti_anomalie_ore_e_assenze()
        {
            var oggi = ContestoDiTest.Oggi;
            var istante = RichiesteTempo.InizioSlot(oggi, Slot.Dalle12Alle18);
            await using var db = ContestoDiTest.ConSeed();
            var anna = await db.Dipendenti.Include(d => d.Patenti).Include(d => d.Ruoli).Include(d => d.Utente)
                .SingleAsync(d => d.Utente.Email == "anna.conti@portplanner.it");
            var paolo = await db.Dipendenti.Include(d => d.Utente)
                .SingleAsync(d => d.Utente.Email == "paolo.riva@portplanner.it");
            anna.RuoloPrincipale = Ruolo.Gruista;
            if (!anna.Ruoli.Any(r => r.Ruolo == Ruolo.Muletista))
                anna.Ruoli.Add(new DipendenteRuolo { Ruolo = Ruolo.Muletista });
            anna.Patenti.Single(p => p.Tipo == TipoPatente.Gru).Scadenza = oggi.AddDays(-1);
            db.Assenze.RemoveRange(db.Assenze.Where(a => a.DipendenteId == anna.Id && a.Dal <= oggi && a.Al >= oggi));
            db.Assenze.Add(new Assenza
            {
                DipendenteId = anna.Id, Tipo = TipoAssenza.Ferie, Stato = StatoAssenza.Approvata, Dal = oggi, Al = oggi.AddDays(1)
            });
            var barca = await db.Barche.FirstAsync();
            db.AssegnazioniTeam.AddRange(
                Turno(barca.Id, anna, oggi, Slot.Dalle0Alle6),
                Turno(barca.Id, anna, oggi, Slot.Dalle12Alle18, nonSvolto: true),
                Turno(barca.Id, anna, oggi, Slot.Dalle18Alle24),
                Turno(barca.Id, paolo, oggi, Slot.Dalle6Alle12));
            await db.SaveChangesAsync();

            var risultato = await ServiziDiTest.Team(db).Query(new TeamCapogruppoQuery
            {
                TeamId = anna.TeamId.Value,
                CapogruppoId = anna.Id,
                Oggi = oggi,
                Istante = istante
            });
            var membriAttesi = await db.Dipendenti.Include(d => d.Utente).Where(d => d.TeamId == anna.TeamId).ToListAsync();
            Assert.Equal(membriAttesi.Select(d => d.Utente.NomeCompleto).Order(),
                risultato.Membri.Select(m => m.Nome).Order());
            var membro = Assert.Single(risultato.Membri, m => m.IsCapogruppo);
            Assert.Equal(anna.Utente.NomeCompleto, membro.Nome);
            Assert.Equal(Ruolo.Gruista, membro.RuoloPrincipale);
            Assert.Equal(new[] { Ruolo.Gruista, Ruolo.Muletista }, membro.Ruoli.Select(r => r.Ruolo));
            Assert.Equal(StatoPatente.Scaduta, membro.Ruoli[0].Patente.Stato);
            Assert.Contains(anna.AnomalieDiTurno(Ruolo.Gruista, oggi).First(), membro.Anomalie);
            var operaio = Assert.Single(risultato.Membri, m => m.Nome == paolo.Utente.NomeCompleto);
            Assert.Contains(paolo.AnomaliaDiAssegnazione(Ruolo.Gruista), operaio.Anomalie);
            Assert.Equal(Ruolo.Operaio, Assert.Single(operaio.Ruoli).Ruolo);

            var assenza = Assert.Single(await ServiziDiTest.Assenze(db).Query(new AssenzeDelGiornoQuery { Data = oggi }),
                a => a.DipendenteId == anna.Id);
            Assert.Equal(assenza.Tipo, membro.Assenza.Tipo);
            Assert.Equal(assenza.Periodo, membro.Assenza.Periodo);
            var turni = await ServiziDiTest.Turni(db).Query(new TurniRiepilogoOreQuery
            {
                DipendenteId = anna.Id,
                Dal = oggi.InizioSettimana(),
                Al = oggi.FineSettimana(),
                Istante = istante
            });
            Assert.Equal(turni.Where(t => t.Stato == StatoTurnoRiepilogo.Svolto).Sum(t => t.Ore), membro.OreSvolte);
            Assert.Equal(turni.Sum(t => t.Ore), membro.OreAssegnate);
            Assert.True(membro.OreAssegnate > membro.OreSvolte);
            Assert.Contains(turni, t => t.Stato == StatoTurnoRiepilogo.NonSvolto && t.Ore == 0);

            var altroTeam = await db.Team.FirstAsync(t => t.Id != anna.TeamId);
            Assert.Null(await ServiziDiTest.Team(db).Query(new TeamCapogruppoQuery
            {
                TeamId = altroTeam.Id,
                CapogruppoId = anna.Id,
                Oggi = oggi,
                Istante = istante
            }));
        }

        private static AssegnazioneTeam Turno(Guid barcaId, Dipendente persona, DateOnly data, Slot slot, bool nonSvolto = false) =>
            new()
            {
                BarcaId = barcaId, TeamId = persona.TeamId.Value, Data = data, Slot = slot,
                Persone = new List<AssegnazionePersona>
                {
                    new() { DipendenteId = persona.Id, Ruolo = Ruolo.Gruista, NonSvolto = nonSvolto }
                }
            };
    }
}
