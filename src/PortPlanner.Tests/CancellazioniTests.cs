using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Disponibilita;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;

namespace PortPlanner.Tests
{
    public class CancellazioniTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly DateTimeOffset Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle6Alle12);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Eliminazione_lavoratore_rimuove_i_suoi_dati_e_conserva_lo_storico_altrui(bool capogruppo)
        {
            var opzioni = ContestoDiTest.Opzioni();
            using var seed = ContestoDiTest.ConSeed(opzioni);
            var persona = Lavoratore(1);
            var collega = Lavoratore(2);
            var esterno = Lavoratore(3);
            var team = NuovoTeam(4, capogruppo ? persona : collega);
            esterno.Team = NuovoTeam(24, esterno);
            team.Membri.Add(capogruppo ? collega : persona);
            var barca = NuovaBarca(seed, 5);
            var turno = Turno(6, barca, capogruppo ? esterno.Team : team, Oggi.AddDays(-1));
            var assegnazione = Assegna(7, turno, persona);
            var lavoroCollega = Assegna(8, turno, collega);
            var supervisore = await seed.Utenti.SingleAsync(u => u.IsSupervisore);
            var mittente = capogruppo ? esterno : collega;
            var accettata = RichiestaPer(9, turno, persona, mittente.UtenteId, capogruppo ? persona.UtenteId : collega.UtenteId);
            accettata.Stato = StatoRichiesta.Accettata;
            accettata.DecisoreId = supervisore.Id;
            accettata.DecisaIl = Istante.AddDays(-2);
            accettata.AssegnazionePersonaId = assegnazione.Id;
            var futuro = Turno(20, barca, team, Oggi.AddDays(1));
            var pendente = RichiestaPer(10, futuro, persona, mittente.UtenteId, capogruppo ? persona.UtenteId : collega.UtenteId,
                capogruppo ? esterno.Team : team);
            var inviata = RichiestaPer(11, futuro, esterno, persona.UtenteId, esterno.UtenteId);
            var ricevuta = RichiestaPer(12, futuro, collega, esterno.UtenteId, persona.UtenteId, esterno.Team);
            ricevuta.Slot = Slot.Dalle12Alle18;
            var decisa = RichiestaPer(13, turno, collega, esterno.UtenteId, persona.UtenteId, esterno.Team);
            decisa.Slot = Slot.Dalle12Alle18;
            decisa.Stato = StatoRichiesta.Rifiutata;
            decisa.DecisoreId = persona.UtenteId;
            decisa.DecisaIl = Istante.AddDays(-3);
            var assenza = Ferie(14, persona, supervisore.Id);
            var altraAssenza = Ferie(15, collega, supervisore.Id);
            // Il decisore è un dato storico preesistente. Oggi il capogruppo non può decidere sulle assenze.
            var assenzaConDecisoreStorico = Ferie(21, collega, persona.UtenteId);
            assenzaConDecisoreStorico.Dal = Oggi.AddDays(-9);
            assenzaConDecisoreStorico.Al = Oggi.AddDays(-8);
            assenzaConDecisoreStorico.DecisaIl = Istante.AddDays(-10);
            var disponibilita = new DisponibilitaGiorno { Id = Id(16), Dipendente = esterno, Data = Oggi, Disponibile = true };
            if (!capogruppo)
            {
                persona.TipoContratto = TipoContratto.AChiamata;
                persona.OreSettimanali = null;
                disponibilita.Dipendente = persona;
            }
            persona.Ruoli.Add(new DipendenteRuolo { Ruolo = Ruolo.Muletista });
            persona.Patenti.Add(new Patente { Tipo = TipoPatente.Muletto, Scadenza = Oggi.AddMonths(6) });
            seed.AssegnazioniTeam.AddRange(turno, futuro);
            seed.Dipendenti.Add(esterno);
            seed.Richieste.AddRange(accettata, pendente);
            if (capogruppo)
                seed.Richieste.AddRange(inviata, ricevuta, decisa);
            seed.Assenze.AddRange(assenza, altraAssenza, assenzaConDecisoreStorico);
            seed.DisponibilitaGiorni.Add(disponibilita);
            seed.PreferenzeSlot.Add(new PreferenzaSlot { Id = Id(17), Dipendente = persona, Slot = Slot.Dalle6Alle12 });
            seed.Notifiche.Add(new Notifica { Id = Id(18), Dipendente = persona, Titolo = "Ferie approvate" });
            if (capogruppo)
                seed.Avvisi.Add(new Avviso { Id = Id(19), Capogruppo = persona, Titolo = "Richiesta ricevuta" });
            await seed.SaveChangesAsync();
            var storicoTurno = StatoTurno(turno);
            var storicoCollega = StatoPersona(lavoroCollega);
            var assenzeDaConservare = await seed.Assenze.AsNoTracking()
                .Where(a => a.DipendenteId != persona.Id && a.Id != assenzaConDecisoreStorico.Id)
                .OrderBy(a => a.Id).ToListAsync();
            var assenzaStoricaAttesa = StatoAssenzaPersistita(assenzaConDecisoreStorico);
            assenzaStoricaAttesa.DecisoreId = null;
            var storicoAccettata = DatiRichiesta(accettata);
            var storicoDecisa = DatiRichiesta(decisa);

            await Elimina(opzioni, persona.Id, capogruppo ? collega.Id : null);

            using var lettura = ContestoDiTest.Apri(opzioni);
            Assert.False(await lettura.Dipendenti.AnyAsync(d => d.Id == persona.Id));
            Assert.False(await lettura.Utenti.AnyAsync(u => u.Id == persona.UtenteId));
            Assert.False(await lettura.Assenze.AnyAsync(a => a.Id == assenza.Id || a.DipendenteId == persona.Id));
            Assert.False(await lettura.DipendentiRuoli.AnyAsync(r => r.DipendenteId == persona.Id));
            Assert.False(await lettura.Patenti.AnyAsync(p => p.DipendenteId == persona.Id));
            Assert.False(await lettura.DisponibilitaGiorni.AnyAsync(d => d.DipendenteId == persona.Id));
            Assert.Equal(capogruppo, await lettura.DisponibilitaGiorni.AnyAsync(d => d.Id == disponibilita.Id));
            Assert.False(await lettura.PreferenzeSlot.AnyAsync(p => p.DipendenteId == persona.Id));
            Assert.False(await lettura.Notifiche.AnyAsync(n => n.DipendenteId == persona.Id));
            Assert.False(await lettura.Avvisi.AnyAsync(a => a.CapogruppoId == persona.Id));
            Assert.False(await lettura.AssegnazioniPersone.AnyAsync(p => p.DipendenteId == persona.Id));
            Assert.Equal(storicoTurno, StatoTurno(await lettura.AssegnazioniTeam.SingleAsync(a => a.Id == turno.Id)));
            Assert.Equal(storicoCollega, StatoPersona(await lettura.AssegnazioniPersone.SingleAsync(p => p.Id == lavoroCollega.Id)));
            var teamRimasto = await lettura.Team.Include(t => t.Membri).SingleAsync(t => t.Id == team.Id);
            Assert.Null(teamRimasto.DataArchiviazione);
            Assert.Equal(collega.Id, teamRimasto.CapogruppoId);
            Assert.Equal(collega.Id, Assert.Single(teamRimasto.Membri).Id);
            var assenzaStoricaRimasta = await lettura.Assenze.SingleAsync(a => a.Id == assenzaConDecisoreStorico.Id);
            Assert.Equal(assenzaStoricaAttesa, StatoAssenzaPersistita(assenzaStoricaRimasta));
            var altreAssenzePersistite = await lettura.Assenze.AsNoTracking()
                .Where(a => a.Id != assenzaConDecisoreStorico.Id).OrderBy(a => a.Id).ToListAsync();
            Assert.Equal(assenzeDaConservare.Select(StatoAssenzaPersistita), altreAssenzePersistite.Select(StatoAssenzaPersistita));

            var accettataRimasta = await lettura.Richieste.SingleAsync(r => r.Id == accettata.Id);
            Assert.Equal(storicoAccettata, DatiRichiesta(accettataRimasta));
            Assert.Equal(accettata.DecisoreId, accettataRimasta.DecisoreId);
            Assert.Equal(StatoRichiesta.Accettata, accettataRimasta.Stato);
            Assert.Null(accettataRimasta.DipendenteId);
            Assert.Equal(persona.Id, accettataRimasta.DipendenteIdStorico);
            Assert.Null(accettataRimasta.AssegnazionePersonaId);
            Assert.Equal(assegnazione.Id, accettataRimasta.AssegnazionePersonaIdStorico);
            Assert.Equal(persona.Id, accettataRimasta.AssegnazioneDipendenteIdStorico);
            var annullata = await lettura.Richieste.SingleAsync(r => r.Id == pendente.Id);
            Assert.Equal(StatoRichiesta.Annullata, annullata.Stato);
            Assert.Null(annullata.DipendenteId);
            Assert.Equal(persona.Id, annullata.DipendenteIdStorico);
            if (capogruppo)
            {
                var senzaMittente = await lettura.Richieste.SingleAsync(r => r.Id == inviata.Id);
                Assert.Equal(StatoRichiesta.Annullata, senzaMittente.Stato);
                Assert.Null(senzaMittente.RichiedenteId);
                Assert.Equal(esterno.UtenteId, senzaMittente.DestinatarioId);
                var senzaDestinatario = await lettura.Richieste.SingleAsync(r => r.Id == ricevuta.Id);
                Assert.Equal(StatoRichiesta.Annullata, senzaDestinatario.Stato);
                Assert.Equal(esterno.UtenteId, senzaDestinatario.RichiedenteId);
                Assert.Null(senzaDestinatario.DestinatarioId);
                var senzaDecisore = await lettura.Richieste.SingleAsync(r => r.Id == decisa.Id);
                Assert.Equal(storicoDecisa, DatiRichiesta(senzaDecisore));
                Assert.Equal(StatoRichiesta.Rifiutata, senzaDecisore.Stato);
                Assert.Equal(collega.Id, senzaDecisore.DipendenteId);
                Assert.Null(senzaDecisore.DecisoreId);
            }
        }

        [Fact]
        public async Task Eliminazione_ultimo_lavoratore_archivia_il_team_e_libera_solo_gli_slot_futuri()
        {
            var opzioni = ContestoDiTest.Opzioni();
            using var seed = ContestoDiTest.ConSeed(opzioni);
            var ultimo = Lavoratore(1);
            var team = NuovoTeam(2, ultimo);
            var esterno = Lavoratore(3);
            var altroTeam = NuovoTeam(4, esterno);
            var barca = NuovaBarca(seed, 5);
            barca.Gestione = new GestioneBarca { TeamGestoreId = team.Id };
            var passato = Turno(6, barca, team, Oggi.AddDays(-1));
            var storico = Assegna(7, passato, esterno);
            var futuro = Turno(8, barca, team, Oggi.AddDays(1));
            var daLiberare = Assegna(9, futuro, esterno);
            var altroTurno = Turno(10, barca, altroTeam, Oggi.AddDays(2));
            var altraPersona = Assegna(11, altroTurno, esterno);
            var richiesta = RichiestaPer(12, futuro, esterno, ultimo.UtenteId, esterno.UtenteId);
            richiesta.Stato = StatoRichiesta.Accettata;
            richiesta.AssegnazionePersonaId = daLiberare.Id;
            seed.AssegnazioniTeam.AddRange(passato, futuro, altroTurno);
            seed.Richieste.Add(richiesta);
            await seed.SaveChangesAsync();
            var nomeCapogruppo = ultimo.Utente.NomeCompleto;
            var statoPassato = StatoTurno(passato);
            var statoStorico = StatoPersona(storico);
            var statoAltroTurno = StatoTurno(altroTurno);
            var statoAltraPersona = StatoPersona(altraPersona);
            var versioneAltroTeam = altroTeam.Versione;

            await Elimina(opzioni, ultimo.Id, null);

            using var lettura = ContestoDiTest.Apri(opzioni);
            var archiviato = await lettura.Team.Include(t => t.Membri).SingleAsync(t => t.Id == team.Id);
            Assert.Equal(Istante, archiviato.DataArchiviazione);
            Assert.Null(archiviato.CapogruppoId);
            Assert.Equal(nomeCapogruppo, archiviato.CapogruppoStorico);
            Assert.Empty(archiviato.Membri);
            Assert.Null((await lettura.GestioniBarche.SingleAsync(g => g.BarcaId == barca.Id)).TeamGestoreId);
            var rimasto = await lettura.AssegnazioniTeam.SingleAsync(a => a.TeamId == team.Id);
            Assert.Equal(statoPassato, StatoTurno(rimasto));
            Assert.Equal(statoStorico, StatoPersona(await lettura.AssegnazioniPersone.SingleAsync(p => p.AssegnazioneTeamId == passato.Id)));
            Assert.False(await lettura.AssegnazioniPersone.AnyAsync(p => p.AssegnazioneTeamId == futuro.Id));
            Assert.Equal(statoAltroTurno, StatoTurno(await lettura.AssegnazioniTeam.SingleAsync(a => a.Id == altroTurno.Id)));
            Assert.Equal(statoAltraPersona, StatoPersona(await lettura.AssegnazioniPersone.SingleAsync(p => p.Id == altraPersona.Id)));
            var altro = await lettura.Team.Include(t => t.Membri).SingleAsync(t => t.Id == altroTeam.Id);
            Assert.Equal(esterno.Id, altro.CapogruppoId);
            Assert.Equal(versioneAltroTeam, altro.Versione);
            Assert.Null(altro.DataArchiviazione);
            Assert.Equal(esterno.Id, Assert.Single(altro.Membri).Id);
            var scollegata = await lettura.Richieste.SingleAsync(r => r.Id == richiesta.Id);
            Assert.Equal(StatoRichiesta.Accettata, scollegata.Stato);
            Assert.Null(scollegata.TeamRichiedenteId);
            Assert.Equal(team.Id, scollegata.TeamRichiedenteIdStorico);
            Assert.Equal(team.Nome, scollegata.TeamRichiedenteNomeStorico);
            Assert.Null(scollegata.AssegnazionePersonaId);
            Assert.Equal(daLiberare.Id, scollegata.AssegnazionePersonaIdStorico);
            Assert.Equal(esterno.Id, scollegata.AssegnazioneDipendenteIdStorico);
        }

        [Fact]
        public async Task Rimozione_team_con_richieste_e_persone_non_altera_gli_altri_slot()
        {
            var opzioni = ContestoDiTest.Opzioni();
            using var seed = ContestoDiTest.ConSeed(opzioni);
            var leader = Lavoratore(1);
            var ospite = Lavoratore(2);
            var candidato = Lavoratore(3);
            var team = NuovoTeam(4, leader);
            var barca = NuovaBarca(seed, 5);
            var supervisore = await seed.Utenti.SingleAsync(u => u.IsSupervisore);
            var turno = Turno(6, barca, team, Oggi.AddDays(1));
            var altro = Turno(7, barca, team, turno.Data, Slot.Dalle12Alle18);
            Assegna(8, turno, leader);
            var persona = Assegna(9, turno, ospite);
            var altraPersona = Assegna(10, altro, ospite);
            var accettata = RichiestaPer(11, turno, ospite, leader.UtenteId, supervisore.Id);
            accettata.AssegnazionePersonaId = persona.Id;
            accettata.Stato = StatoRichiesta.Accettata;
            var pendente = RichiestaPer(12, turno, candidato, leader.UtenteId, supervisore.Id);
            var altraRichiesta = RichiestaPer(13, altro, ospite, leader.UtenteId, supervisore.Id);
            altraRichiesta.AssegnazionePersonaId = altraPersona.Id;
            altraRichiesta.Stato = StatoRichiesta.Accettata;
            seed.AssegnazioniTeam.AddRange(turno, altro);
            seed.Dipendenti.Add(candidato);
            seed.Richieste.AddRange(accettata, pendente, altraRichiesta);
            await seed.SaveChangesAsync();
            var statoAltroTurno = StatoTurno(altro);
            var statoAltraPersona = StatoPersona(altraPersona);
            var datiAltraRichiesta = DatiRichiesta(altraRichiesta);
            var storicoAccettata = DatiRichiesta(accettata);

            using (var scrittura = ContestoDiTest.Apri(opzioni))
                await ServiziDiTest.Pianificazione(scrittura).Handle(new RimuoviTeamCommand
                {
                    BarcaId = barca.Id, Data = turno.Data, Slot = turno.Slot, TeamAttualeId = team.Id,
                    Oggi = Oggi, Istante = Istante
                });

            using var lettura = ContestoDiTest.Apri(opzioni);
            Assert.False(await lettura.AssegnazioniTeam.AnyAsync(a => a.Id == turno.Id));
            Assert.False(await lettura.AssegnazioniPersone.AnyAsync(p => p.AssegnazioneTeamId == turno.Id));
            Assert.Equal(statoAltroTurno, StatoTurno(await lettura.AssegnazioniTeam.SingleAsync(a => a.Id == altro.Id)));
            Assert.Equal(statoAltraPersona, StatoPersona(await lettura.AssegnazioniPersone.SingleAsync(p => p.Id == altraPersona.Id)));
            var scollegata = await lettura.Richieste.SingleAsync(r => r.Id == accettata.Id);
            Assert.Equal(storicoAccettata, DatiRichiesta(scollegata));
            Assert.Equal(StatoRichiesta.Accettata, scollegata.Stato);
            Assert.Null(scollegata.AssegnazionePersonaId);
            Assert.Equal(persona.Id, scollegata.AssegnazionePersonaIdStorico);
            Assert.Equal(ospite.Id, scollegata.AssegnazioneDipendenteIdStorico);
            Assert.Equal(StatoRichiesta.Annullata, (await lettura.Richieste.SingleAsync(r => r.Id == pendente.Id)).Stato);
            var intatta = await lettura.Richieste.SingleAsync(r => r.Id == altraRichiesta.Id);
            Assert.Equal(datiAltraRichiesta, DatiRichiesta(intatta));
            Assert.Equal(StatoRichiesta.Accettata, intatta.Stato);
            Assert.Equal(altraPersona.Id, intatta.AssegnazionePersonaId);
            Assert.Null((await lettura.Team.SingleAsync(t => t.Id == team.Id)).DataArchiviazione);
            Assert.Equal(3, await lettura.Dipendenti.CountAsync(d => d.Id == leader.Id || d.Id == ospite.Id || d.Id == candidato.Id));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("assegnazione")]
        [InlineData("gestione")]
        [InlineData("richiesta")]
        public async Task Undo_creazione_team_non_lascia_riferimenti_orfani(string collegamento)
        {
            var opzioni = ContestoDiTest.Opzioni();
            using var seed = ContestoDiTest.ConSeed(opzioni);
            var leader = Lavoratore(1);
            var esterno = Lavoratore(2);
            var barca = NuovaBarca(seed, 3);
            var supervisore = await seed.Utenti.SingleAsync(u => u.IsSupervisore);
            seed.AddRange(leader, esterno, barca);
            await seed.SaveChangesAsync();
            var crea = new CreaTeamCommand { Nome = "Team appena creato", CapogruppoId = leader.Id };
            using var scrittura = ContestoDiTest.Apri(opzioni);
            var servizio = ServiziDiTest.Team(scrittura);
            var team = await scrittura.Team.FindAsync((await servizio.Handle(crea)).Id);
            var turno = Turno(4, barca, team, Oggi.AddDays(1));
            var richiesta = RichiestaPer(5, turno, esterno, leader.UtenteId, supervisore.Id);
            using (var altriDati = ContestoDiTest.Apri(opzioni))
            {
                switch (collegamento)
                {
                    case "assegnazione":
                        altriDati.AssegnazioniTeam.Add(new AssegnazioneTeam
                        {
                            Id = turno.Id, BarcaId = barca.Id, TeamId = team.Id, Data = turno.Data, Slot = turno.Slot
                        });
                        break;
                    case "gestione":
                        altriDati.GestioniBarche.Add(new GestioneBarca { BarcaId = barca.Id, TeamGestoreId = team.Id });
                        break;
                    case "richiesta":
                        altriDati.Richieste.Add(richiesta);
                        break;
                }
                await altriDati.SaveChangesAsync();
            }
            var undo = new AnnullaOperazioneTeamCommand { Snapshot = crea.Ripristino };
            if (collegamento == null)
                await servizio.Handle(undo);
            else
                Assert.Contains("dati collegati", (await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(undo))).Message);

            using var lettura = ContestoDiTest.Apri(opzioni);
            var superstite = await lettura.Dipendenti.Include(d => d.Utente).SingleAsync(d => d.Id == leader.Id);
            Assert.Equal(leader.Utente.Email, superstite.Utente.Email);
            Assert.Equal(collegamento == null ? (Guid?)null : team.Id, superstite.TeamId);
            Assert.Equal(collegamento != null, await lettura.Team.AnyAsync(t => t.Id == team.Id && t.CapogruppoId == leader.Id));
            if (collegamento == null)
                Assert.False(await lettura.Team.AnyAsync(t => t.Id == team.Id));
            Assert.Equal(collegamento == "assegnazione", await lettura.AssegnazioniTeam.AnyAsync(a => a.Id == turno.Id && a.TeamId == team.Id));
            Assert.Equal(collegamento == "gestione", await lettura.GestioniBarche.AnyAsync(g => g.BarcaId == barca.Id && g.TeamGestoreId == team.Id));
            Assert.Equal(collegamento == "richiesta", await lettura.Richieste.AnyAsync(r => r.Id == richiesta.Id && r.TeamRichiedenteId == team.Id));
        }

        private static async Task Elimina(DbContextOptions<PortPlannerDbContext> opzioni, Guid id, Guid? sostituto)
        {
            using var scrittura = ContestoDiTest.Apri(opzioni);
            var servizio = ServiziDiTest.Anagrafica(scrittura);
            var anteprima = await servizio.Query(new AnteprimaEliminazioneQuery { Id = id, Istante = Istante });
            await servizio.Handle(new EliminaLavoratoreCommand
            {
                Id = id, SostitutoId = sostituto, Istante = Istante, Versione = anteprima.Versione
            });
        }

        private static Guid Id(int numero) => new(numero, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

        private static Dipendente Lavoratore(int numero) => new()
        {
            Id = Id(numero), UtenteId = Id(100 + numero),
            Utente = new Utente
            {
                Id = Id(100 + numero), Nome = "Lavoratore", Cognome = $"Prova {numero}",
                Email = $"lavoratore{numero}@example.test", PasswordHash = Utente.CalcolaHash("prova")
            },
            TipoContratto = TipoContratto.AContratto, OreSettimanali = 36,
            DataInizioContratto = Oggi.AddYears(-1), RuoloPrincipale = Ruolo.Operaio
        };

        private static Team NuovoTeam(int numero, Dipendente leader) => new()
        {
            Id = Id(numero), Nome = $"Squadra di prova {numero}", Capogruppo = leader, Membri = { leader }
        };

        private static Barca NuovaBarca(PortPlannerDbContext db, int numero) => new()
        {
            Id = Id(numero), Nome = "Barca di prova", SitoId = db.Siti.OrderBy(s => s.Ordine).First().Id,
            Arrivo = Oggi.AddDays(-2), Partenza = Oggi.AddDays(3), QuantitaMerce = 100
        };

        private static AssegnazioneTeam Turno(int numero, Barca barca, Team team, DateOnly data, Slot slot = Slot.Dalle6Alle12) => new()
        {
            Id = Id(numero), Barca = barca, BarcaId = barca.Id, Team = team, TeamId = team.Id,
            Data = data, Slot = slot, Origine = OrigineAssegnazione.Capogruppo
        };

        private static AssegnazionePersona Assegna(int numero, AssegnazioneTeam turno, Dipendente persona)
        {
            var riga = new AssegnazionePersona
            {
                Id = Id(numero), AssegnazioneTeamId = turno.Id, Dipendente = persona, DipendenteId = persona.Id,
                Ruolo = Ruolo.Operaio, AssegnatoIl = Istante.AddDays(-3)
            };
            turno.Persone.Add(riga);
            return riga;
        }

        private static Richiesta RichiestaPer(int numero, AssegnazioneTeam turno, Dipendente persona,
            Guid mittente, Guid destinatario, Team teamRichiedente = null)
        {
            teamRichiedente ??= turno.Team;
            return new Richiesta
            {
                Id = Id(numero), BarcaId = turno.BarcaId, Data = turno.Data, Slot = turno.Slot,
                TeamRichiedenteId = teamRichiedente.Id, TeamRichiedenteIdStorico = teamRichiedente.Id,
                TeamRichiedenteNomeStorico = teamRichiedente.Nome, DipendenteId = persona.Id, Ruolo = Ruolo.Operaio,
                RichiedenteId = mittente, DestinatarioId = destinatario
            };
        }

        private static Assenza Ferie(int numero, Dipendente persona, Guid decisore) => new()
        {
            Id = Id(numero), DipendenteId = persona.Id, DecisoreId = decisore, Tipo = TipoAssenza.Ferie,
            Stato = StatoAssenza.Approvata, Dal = Oggi.AddDays(-5), Al = Oggi.AddDays(-4), DecisaIl = Istante.AddDays(-6)
        };

        private static (Guid Id, Guid DipendenteId, Guid? DecisoreId, TipoAssenza Tipo, DateOnly Dal, DateOnly Al,
            string Motivo, StatoAssenza Stato, string MotivoRifiuto, DateTimeOffset? DecisaIl) StatoAssenzaPersistita(Assenza a) =>
            (a.Id, a.DipendenteId, a.DecisoreId, a.Tipo, a.Dal, a.Al, a.Motivo, a.Stato, a.MotivoRifiuto, a.DecisaIl);

        private static (Guid, Guid, Guid, DateOnly, Slot, OrigineAssegnazione) StatoTurno(AssegnazioneTeam a) =>
            (a.Id, a.TeamId, a.BarcaId, a.Data, a.Slot, a.Origine);

        private static (Guid, Guid, Guid, Ruolo, bool, DateTimeOffset?) StatoPersona(AssegnazionePersona p) =>
            (p.Id, p.AssegnazioneTeamId, p.DipendenteId, p.Ruolo, p.NonSvolto, p.AssegnatoIl);

        private static (Guid, DateOnly, Slot, Ruolo, DateTimeOffset?, Guid, string) DatiRichiesta(Richiesta r) =>
            (r.BarcaId, r.Data, r.Slot, r.Ruolo, r.DecisaIl, r.TeamRichiedenteIdStorico, r.TeamRichiedenteNomeStorico);
    }
}
