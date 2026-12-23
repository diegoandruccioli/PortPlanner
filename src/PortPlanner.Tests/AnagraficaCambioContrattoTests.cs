using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Disponibilita;

namespace PortPlanner.Tests
{
    // Cambio del contratto del lavoratore, con anteprima, applicazione e annullamento.
    public class AnagraficaCambioContrattoTests
    {
        private static readonly DateTimeOffset Istante = new(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);

        private static async Task AggiungiTurno(
            PortPlanner.Services.PortPlannerDbContext contesto,
            Guid dipendenteId,
            Guid teamId,
            Guid barcaId,
            DateOnly data,
            Slot slot)
        {
            var turno = new AssegnazioneTeam
            {
                BarcaId = barcaId,
                TeamId = teamId,
                Data = data,
                Slot = slot,
                Origine = OrigineAssegnazione.Supervisore
            };
            turno.Persone.Add(new AssegnazionePersona
            {
                DipendenteId = dipendenteId,
                Ruolo = Ruolo.Operaio
            });
            contesto.AssegnazioniTeam.Add(turno);
            await contesto.SaveChangesAsync();
        }

        [Fact]
        public async Task Contratto_a_chiamata_cambia_il_lavoratore_e_i_messaggi()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = contesto.Dipendenti.Include(d => d.Utente).Include(d => d.Ruoli)
                .Include(d => d.Patenti).Include(d => d.Team)
                .Single(d => d.Utente.Cognome == "Neri");
            var ruoli = dipendente.Ruoli.Select(r => r.Ruolo).ToArray();
            var patenti = dipendente.Patenti.Select(p => p.Tipo).ToArray();
            var teamId = dipendente.TeamId;
            var capogruppoId = dipendente.Team?.CapogruppoId;
            var turni = await contesto.AssegnazioniPersone
                .CountAsync(p => p.DipendenteId == dipendente.Id && p.NonSvolto == false);

            var servizio = ServiziDiTest.Anagrafica(contesto);
            var anteprima = await servizio.Query(new AnteprimaCambioContrattoQuery(
                dipendente.Id, ContestoDiTest.Oggi, Istante));
            var risultato = await servizio.Handle(new CambiaContrattoCommand(
                dipendente.Id, TipoContratto.AChiamata, null, anteprima.Versione,
                ContestoDiTest.Oggi, Istante, "Mario Rossi"));

            Assert.Equal("Giorgio Neri", risultato.Nome);
            Assert.Equal(TipoContratto.AChiamata, risultato.NuovoTipo);
            Assert.Null(risultato.OreSettimanali);
            Assert.Equal(TipoContratto.AChiamata, dipendente.TipoContratto);
            Assert.Null(dipendente.OreSettimanali);
            Assert.Equal(TipoContratto.AContratto, dipendente.TipoContrattoPrecedente);
            Assert.Equal(36, dipendente.OreSettimanaliPrecedenti);
            Assert.Equal(ContestoDiTest.Oggi, dipendente.DataCambioContratto);
            Assert.Equal(teamId, dipendente.TeamId);
            Assert.Equal(capogruppoId, dipendente.Team?.CapogruppoId);
            Assert.Equal(ruoli, dipendente.Ruoli.Select(r => r.Ruolo).ToArray());
            Assert.Equal(patenti, dipendente.Patenti.Select(p => p.Tipo).ToArray());
            Assert.Equal(turni, await contesto.AssegnazioniPersone
                .CountAsync(p => p.DipendenteId == dipendente.Id && p.NonSvolto == false));

            var notifica = await contesto.Notifiche
                .SingleAsync(n => n.DipendenteId == dipendente.Id && n.Tipo == TipoNotifica.ContrattoCambiato);
            Assert.Equal("Contratto cambiato", notifica.Titolo);
            Assert.Equal("/Dipendente/Disponibilita", notifica.Link);
            var avviso = await contesto.Avvisi
                .SingleAsync(a => a.Tipo == TipoAvvisoInformativo.CambioContratto
                    && a.CapogruppoId == capogruppoId);
            Assert.Contains("Giorgio Neri", avviso.Titolo);
        }

        [Theory]
        [InlineData(36)]
        [InlineData(38)]
        public async Task Chiamata_a_contratto_cancella_la_disponibilita_e_rispetta_il_monte(int ore)
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = contesto.Dipendenti.Include(d => d.Utente).Include(d => d.Team)
                .Single(d => d.Utente.Cognome == "Marini");

            var servizio = ServiziDiTest.Anagrafica(contesto);
            var anteprima = await servizio.Query(new AnteprimaCambioContrattoQuery(
                dipendente.Id, ContestoDiTest.Oggi, Istante));
            var risultato = await servizio.Handle(new CambiaContrattoCommand(
                dipendente.Id, TipoContratto.AContratto, ore, anteprima.Versione,
                ContestoDiTest.Oggi, Istante, "Mario Rossi"));

            Assert.Equal(TipoContratto.AContratto, risultato.NuovoTipo);
            Assert.Equal(ore, risultato.OreSettimanali);
            Assert.Equal(TipoContratto.AContratto, dipendente.TipoContratto);
            Assert.Equal(ore, dipendente.OreSettimanali);
            Assert.False(await contesto.DisponibilitaGiorni
                .AnyAsync(r => r.DipendenteId == dipendente.Id && r.Data >= ContestoDiTest.Oggi));
        }

        [Fact]
        public async Task Le_ore_obbligatorie_e_il_tipo_stesso_vengono_bloccati()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var luigi = contesto.Dipendenti.Include(d => d.Utente)
                .Single(d => d.Utente.Cognome == "Marini");
            var servizio = ServiziDiTest.Anagrafica(contesto);

            foreach (var ore in new int?[] { null, 40 })
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    servizio.Handle(new CambiaContrattoCommand(luigi.Id, TipoContratto.AContratto,
                        ore, "qualunque", ContestoDiTest.Oggi, Istante, "Mario Rossi")));
            }

            var neri = contesto.Dipendenti.Include(d => d.Utente)
                .Single(d => d.Utente.Cognome == "Neri");
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servizio.Handle(new CambiaContrattoCommand(neri.Id, TipoContratto.AContratto,
                    36, "qualunque", ContestoDiTest.Oggi, Istante, "Mario Rossi")));
        }

        [Fact]
        public async Task Il_capogruppo_a_chiamata_e_bloccato_finche_non_cambia_capogruppo()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var luisa = contesto.Dipendenti.Include(d => d.Utente).Include(d => d.Team)
                .Single(d => d.Utente.Cognome == "Bianchi");
            var elena = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Ricci");
            var team = await contesto.Team.Include(t => t.Membri).SingleAsync(t => t.Id == luisa.TeamId);
            var servizio = ServiziDiTest.Anagrafica(contesto);
            var anteprima = await servizio.Query(new AnteprimaCambioContrattoQuery(
                luisa.Id, ContestoDiTest.Oggi, Istante));

            Assert.Equal(team.Nome, anteprima.TeamCapogruppoBloccante);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servizio.Handle(new CambiaContrattoCommand(luisa.Id, TipoContratto.AChiamata,
                    null, anteprima.Versione, ContestoDiTest.Oggi, Istante, "Mario Rossi")));

            team.Capogruppo = elena;
            team.CapogruppoId = elena.Id;
            await contesto.SaveChangesAsync();
            var nuova = await servizio.Query(new AnteprimaCambioContrattoQuery(
                luisa.Id, ContestoDiTest.Oggi, Istante));

            await servizio.Handle(new CambiaContrattoCommand(luisa.Id, TipoContratto.AChiamata,
                null, nuova.Versione, ContestoDiTest.Oggi, Istante, "Mario Rossi"));
            Assert.Equal(TipoContratto.AChiamata, luisa.TipoContratto);
        }

        [Fact]
        public async Task Nessun_avviso_se_il_lavoratore_non_ha_team()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var marta = contesto.Dipendenti.Include(d => d.Utente)
                .Single(d => d.Utente.Cognome == "Pini");
            var servizio = ServiziDiTest.Anagrafica(contesto);
            var anteprima = await servizio.Query(new AnteprimaCambioContrattoQuery(
                marta.Id, ContestoDiTest.Oggi, Istante));
            await servizio.Handle(new CambiaContrattoCommand(marta.Id, TipoContratto.AChiamata,
                null, anteprima.Versione, ContestoDiTest.Oggi, Istante, "Mario Rossi"));

            Assert.False(await contesto.Avvisi
                .AnyAsync(a => a.Tipo == TipoAvvisoInformativo.CambioContratto
                    && a.Data == Istante));
        }

        [Fact]
        public async Task Una_versione_scaduta_viene_rifiutata()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var neri = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Neri");
            var servizio = ServiziDiTest.Anagrafica(contesto);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servizio.Handle(new CambiaContrattoCommand(neri.Id, TipoContratto.AChiamata,
                    null, "versione-scaduta", ContestoDiTest.Oggi, Istante, "Mario Rossi")));
        }

        [Fact]
        public async Task La_versione_36_o_38_restare_stabile_quando_i_turni_sono_uguali()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var luigi = contesto.Dipendenti.Include(d => d.Utente)
                .Single(d => d.Utente.Cognome == "Marini");
            var servizio = ServiziDiTest.Anagrafica(contesto);
            var anteprima = await servizio.Query(new AnteprimaCambioContrattoQuery(
                luigi.Id, ContestoDiTest.Oggi, Istante));

            var risultato = await servizio.Handle(new CambiaContrattoCommand(luigi.Id,
                TipoContratto.AContratto, 38, anteprima.Versione,
                ContestoDiTest.Oggi, Istante, "Mario Rossi"));

            Assert.Equal(38, risultato.OreSettimanali);
        }

        [Fact]
        public async Task Annulla_contratto_a_chiamata_rimuove_solo_la_disponibilita_del_nuovo_periodo()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var neri = contesto.Dipendenti.Include(d => d.Utente)
                .Single(d => d.Utente.Cognome == "Neri");
            var servizio = ServiziDiTest.Anagrafica(contesto);
            contesto.DisponibilitaGiorni.AddRange(
                new DisponibilitaGiorno
                {
                    DipendenteId = neri.Id,
                    Data = ContestoDiTest.Oggi.AddDays(-1),
                    Disponibile = true
                },
                new DisponibilitaGiorno
                {
                    DipendenteId = neri.Id,
                    Data = ContestoDiTest.Oggi.AddDays(1),
                    Disponibile = true
                });
            await contesto.SaveChangesAsync();

            var anteprima = await servizio.Query(new AnteprimaCambioContrattoQuery(
                neri.Id, ContestoDiTest.Oggi, Istante));
            var cambiato = await servizio.Handle(new CambiaContrattoCommand(neri.Id,
                TipoContratto.AChiamata, null, anteprima.Versione,
                ContestoDiTest.Oggi, Istante, "Mario Rossi"));

            await servizio.Handle(new AnnullaCambioContrattoCommand(neri.Id,
                cambiato.Snapshot, cambiato.Versione,
                ContestoDiTest.Oggi, Istante));

            Assert.Equal(1, await contesto.DisponibilitaGiorni
                .CountAsync(r => r.DipendenteId == neri.Id));
        }

        [Fact]
        public async Task I_due_passaggi_consecutivi_mantengono_il_tracciamento()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var giorgio = contesto.Dipendenti.Include(d => d.Utente)
                .Single(d => d.Utente.Cognome == "Neri");
            var servizio = ServiziDiTest.Anagrafica(contesto);

            var prima = await servizio.Query(new AnteprimaCambioContrattoQuery(
                giorgio.Id, ContestoDiTest.Oggi, Istante));
            await servizio.Handle(new CambiaContrattoCommand(giorgio.Id, TipoContratto.AChiamata,
                null, prima.Versione, ContestoDiTest.Oggi, Istante, "Mario Rossi"));
            var secondaData = ContestoDiTest.Oggi.AddDays(10);
            var seconda = await servizio.Query(new AnteprimaCambioContrattoQuery(
                giorgio.Id, secondaData, Istante));
            await servizio.Handle(new CambiaContrattoCommand(giorgio.Id, TipoContratto.AContratto,
                36, seconda.Versione, secondaData, Istante, "Mario Rossi"));

            Assert.Equal(TipoContratto.AContratto, giorgio.TipoContratto);
            Assert.Equal(36, giorgio.OreSettimanali);
            Assert.Equal(TipoContratto.AChiamata, giorgio.TipoContrattoPrecedente);
            Assert.Equal(secondaData, giorgio.DataCambioContratto);
        }

        [Fact]
        public async Task Tre_cambi_nello_stesso_anno_non_contano_due_volte_il_primo_periodo()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = contesto.Dipendenti.Include(d => d.Utente).Include(d => d.Team)
                .Single(d => d.Utente.Cognome == "Neri");
            dipendente.StraordinariPregressi = 0;
            dipendente.AnnoStraordinariPregressi = null;
            contesto.AssegnazioniPersone.RemoveRange(
                contesto.AssegnazioniPersone.Where(p => p.DipendenteId == dipendente.Id));
            await contesto.SaveChangesAsync();

            var primaData = ContestoDiTest.Oggi.AddDays(-17);
            var secondaData = ContestoDiTest.Oggi.AddDays(-8);
            var terzaData = ContestoDiTest.Oggi;
            var teamId = dipendente.TeamId.Value;
            var barcaId = await contesto.AssegnazioniTeam
                .Select(a => a.BarcaId)
                .FirstAsync();

            for (var i = 0; i < 7; i++)
                await AggiungiTurno(contesto, dipendente.Id, teamId, barcaId,
                    primaData.AddDays(-12 + i), Slot.Dalle6Alle12);
            for (var i = 0; i < 7; i++)
                await AggiungiTurno(contesto, dipendente.Id, teamId, barcaId,
                    primaData.AddDays(i), Slot.Dalle6Alle12);
            for (var i = 0; i < 7; i++)
                await AggiungiTurno(contesto, dipendente.Id, teamId, barcaId,
                    secondaData.AddDays(i), Slot.Dalle6Alle12);

            var servizio = ServiziDiTest.Anagrafica(contesto);
            Assert.Equal(21, await contesto.AssegnazioniPersone
                .CountAsync(p => p.DipendenteId == dipendente.Id && p.NonSvolto == false));
            Assert.Equal(7, await contesto.AssegnazioniPersone
                .Include(p => p.AssegnazioneTeam)
                .CountAsync(p => p.DipendenteId == dipendente.Id
                    && p.AssegnazioneTeam.Data < primaData));
            Assert.Equal(6, RegoleContrattuali.StraordinariNellAnno(
                new DatiContratto(TipoContratto.AContratto, 36),
                Enumerable.Range(0, 7).Select(i =>
                    (primaData.AddDays(-12 + i), Slot.Dalle6Alle12)).ToList(),
                primaData.Year));
            Assert.Equal(6, await new PortPlanner.Services.Validazione.ValidazioneService(contesto).Query(
                new StraordinariPrimaDiQuery
                {
                    DipendenteId = dipendente.Id,
                    Anno = primaData.Year,
                    Prima = primaData
                }));
            var prima = await servizio.Query(new AnteprimaCambioContrattoQuery(
                dipendente.Id, primaData, Istante));
            await servizio.Handle(new CambiaContrattoCommand(dipendente.Id,
                TipoContratto.AChiamata, null, prima.Versione,
                primaData, Istante, "Mario Rossi"));
            Assert.Equal(6, dipendente.StraordinariPregressi);

            var seconda = await servizio.Query(new AnteprimaCambioContrattoQuery(
                dipendente.Id, secondaData, Istante));
            await servizio.Handle(new CambiaContrattoCommand(dipendente.Id,
                TipoContratto.AContratto, 36, seconda.Versione,
                secondaData, Istante, "Mario Rossi"));

            var terza = await servizio.Query(new AnteprimaCambioContrattoQuery(
                dipendente.Id, terzaData, Istante));
            await servizio.Handle(new CambiaContrattoCommand(dipendente.Id,
                TipoContratto.AChiamata, null, terza.Versione,
                terzaData, Istante, "Mario Rossi"));

            Assert.Equal(12, dipendente.StraordinariPregressi);
        }

        [Fact]
        public async Task Annulla_da_contratto_a_chiamata_ripristina_e_toglie_i_messaggi()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var neri = contesto.Dipendenti.Include(d => d.Utente)
                .Single(d => d.Utente.Cognome == "Neri");
            var servizio = ServiziDiTest.Anagrafica(contesto);
            var anteprima = await servizio.Query(new AnteprimaCambioContrattoQuery(
                neri.Id, ContestoDiTest.Oggi, Istante));
            var cambiato = await servizio.Handle(new CambiaContrattoCommand(neri.Id,
                TipoContratto.AChiamata, null, anteprima.Versione,
                ContestoDiTest.Oggi, Istante, "Mario Rossi"));

            await servizio.Handle(new AnnullaCambioContrattoCommand(neri.Id, cambiato.Snapshot,
                cambiato.Versione, ContestoDiTest.Oggi, Istante));

            Assert.Equal(TipoContratto.AContratto, neri.TipoContratto);
            Assert.Equal(36, neri.OreSettimanali);
            Assert.Null(neri.TipoContrattoPrecedente);
            Assert.Null(neri.DataCambioContratto);
            Assert.False(await contesto.Notifiche
                .AnyAsync(n => n.DipendenteId == neri.Id && n.Tipo == TipoNotifica.ContrattoCambiato));
            Assert.False(await contesto.Avvisi
                .AnyAsync(a => a.Tipo == TipoAvvisoInformativo.CambioContratto));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servizio.Handle(new AnnullaCambioContrattoCommand(neri.Id, cambiato.Snapshot,
                    cambiato.Versione, ContestoDiTest.Oggi, Istante)));
        }

        [Fact]
        public async Task Annulla_da_chiamata_a_contratto_ripristina_la_disponibilita()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var luigi = contesto.Dipendenti.Include(d => d.Utente)
                .Single(d => d.Utente.Cognome == "Marini");
            var prima = await contesto.DisponibilitaGiorni
                .Where(r => r.DipendenteId == luigi.Id)
                .Select(r => new { r.Data, r.Disponibile })
                .ToListAsync();
            var servizio = ServiziDiTest.Anagrafica(contesto);
            var anteprima = await servizio.Query(new AnteprimaCambioContrattoQuery(
                luigi.Id, ContestoDiTest.Oggi, Istante));
            var cambiato = await servizio.Handle(new CambiaContrattoCommand(luigi.Id,
                TipoContratto.AContratto, 36, anteprima.Versione,
                ContestoDiTest.Oggi, Istante, "Mario Rossi"));

            await servizio.Handle(new AnnullaCambioContrattoCommand(luigi.Id, cambiato.Snapshot,
                cambiato.Versione, ContestoDiTest.Oggi, Istante));

            Assert.Equal(TipoContratto.AChiamata, luigi.TipoContratto);
            Assert.Null(luigi.OreSettimanali);
            Assert.Equal(prima.Count,
                await contesto.DisponibilitaGiorni.CountAsync(r => r.DipendenteId == luigi.Id));
        }

        [Fact]
        public async Task Annulla_con_versione_cambiata_fallisce()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var marta = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Pini");
            var servizio = ServiziDiTest.Anagrafica(contesto);
            var anteprima = await servizio.Query(new AnteprimaCambioContrattoQuery(
                marta.Id, ContestoDiTest.Oggi, Istante));
            var cambiato = await servizio.Handle(new CambiaContrattoCommand(marta.Id,
                TipoContratto.AChiamata, null, anteprima.Versione,
                ContestoDiTest.Oggi, Istante, "Mario Rossi"));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servizio.Handle(new AnnullaCambioContrattoCommand(marta.Id, cambiato.Snapshot,
                    "versione-cambiata", ContestoDiTest.Oggi, Istante)));
        }

        [Fact]
        public async Task Annulla_con_snapshot_non_valido_fallisce()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var marta = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Pini");
            var servizio = ServiziDiTest.Anagrafica(contesto);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servizio.Handle(new AnnullaCambioContrattoCommand(marta.Id,
                    "{\"DatoMancante\":true}", "versione-qualunque",
                    ContestoDiTest.Oggi, Istante)));
        }
    }
}
