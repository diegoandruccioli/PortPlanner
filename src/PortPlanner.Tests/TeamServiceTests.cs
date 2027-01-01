using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.GestioneTeam;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Validazione;
using PortPlanner.Web.Infrastructure;

namespace PortPlanner.Tests
{
    public class TeamServiceTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly DateTimeOffset IstanteDiProva = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6);
        private static readonly DateTimeOffset Istante = new(2026, 11, 17, 9, 15, 0, TimeSpan.FromHours(1));

        [Theory]
        [InlineData("aggiunta")]
        [InlineData("spostamento")]
        [InlineData("rimozione")]
        [InlineData("rimozione capogruppo")]
        [InlineData("spostamento capogruppo")]
        public async Task R3_modifica_appartenenza_e_annulla_senza_alterare_turni(string azione)
        {
            using var db = ContestoDiTest.ConSeed(Oggi);
            var servizio = new TeamService(db);
            var origine = TeamSeed(db, "Team 2");
            var destinazione = TeamSeed(db, "Team 4");
            var capogruppo = origine.CapogruppoId;
            var sostituto = origine.Membri.First(m => m.Id != capogruppo && m.TipoContratto == TipoContratto.AContratto);
            var aggiunta = azione == "aggiunta";
            var rimozione = azione.StartsWith("rimozione");
            var cambiaCapogruppo = azione.EndsWith("capogruppo");
            var persona = aggiunta ? db.Dipendenti.First(d => d.TeamId == null)
                : cambiaCapogruppo ? origine.Membri.Single(m => m.Id == capogruppo) : sostituto;
            var avvisiIniziali = db.Avvisi.Select(a => a.Id).ToHashSet();
            var turniPersona = new[] { -1, 1 }.Select(giorno => new AssegnazionePersona
            {
                DipendenteId = persona.Id, Ruolo = persona.RuoloPrincipale,
                AssegnazioneTeam = new AssegnazioneTeam
                {
                    TeamId = origine.Id, BarcaId = db.Barche.First().Id, Data = Oggi.AddDays(giorno),
                    Slot = Slot.Dalle6Alle12
                }
            }).ToArray();
            db.AssegnazioniPersone.AddRange(turniPersona);
            await db.SaveChangesAsync();
            var turni = db.AssegnazioniPersone.AsNoTracking().OrderBy(a => a.Id)
                .Select(a => new { a.Id, a.AssegnazioneTeamId, a.DipendenteId, a.Ruolo, a.NonSvolto }).ToArray();
            TeamUndoSnapshot undo = null;
            await servizio.Handle(new ModificaAppartenenzaTeamCommand
            {
                DipendenteId = persona.Id, ProvenienzaId = aggiunta ? null : origine.Id,
                DestinazioneId = rimozione ? null : destinazione.Id, Confermata = !aggiunta,
                NuovoCapogruppoId = cambiaCapogruppo ? sostituto.Id : null, RuoloSezione = persona.RuoloPrincipale,
                Istante = Istante
            }, s => undo = s);
            Assert.Equal(rimozione ? (Guid?)null : destinazione.Id, persona.TeamId);
            Assert.Equal(cambiaCapogruppo ? sostituto.Id : capogruppo, origine.CapogruppoId);
            var destinatari = new List<Guid>();
            if (!aggiunta)
                destinatari.Add(origine.CapogruppoId.Value);
            if (!rimozione)
                destinatari.Add(destinazione.CapogruppoId.Value);
            Assert.Equal(destinatari.OrderBy(id => id), db.Avvisi.AsNoTracking()
                .Where(a => !avvisiIniziali.Contains(a.Id)).Select(a => a.CapogruppoId).ToArray().OrderBy(id => id));
            Assert.Equal(turni, db.AssegnazioniPersone.AsNoTracking().OrderBy(a => a.Id)
                .Select(a => new { a.Id, a.AssegnazioneTeamId, a.DipendenteId, a.Ruolo, a.NonSvolto }).ToArray());

            await servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = undo });
            Assert.Equal(aggiunta ? (Guid?)null : origine.Id, persona.TeamId);
            Assert.Equal(capogruppo, origine.CapogruppoId);
            Assert.Equal(avvisiIniziali.OrderBy(id => id), db.Avvisi.Select(a => a.Id).ToArray().OrderBy(id => id));
            Assert.Equal(turni, db.AssegnazioniPersone.AsNoTracking().OrderBy(a => a.Id)
                .Select(a => new { a.Id, a.AssegnazioneTeamId, a.DipendenteId, a.Ruolo, a.NonSvolto }).ToArray());
        }

        [Theory]
        [InlineData("inesistente")]
        [InlineData("stesso team")]
        [InlineData("archiviato")]
        [InlineData("ruolo")]
        [InlineData("non confermato")]
        [InlineData("senza sostituto")]
        [InlineData("sostituto a chiamata")]
        [InlineData("destinazione senza capogruppo")]
        public async Task R3_rifiuta_comandi_non_validi(string scenario)
        {
            using var db = ContestoDiTest.ConSeed(Oggi);
            var origine = TeamSeed(db, "Team 2");
            var destinazione = TeamSeed(db, "Team 4");
            var senzaTeam = db.Dipendenti.First(d => d.TeamId == null);
            var comando = new ModificaAppartenenzaTeamCommand
            {
                DipendenteId = senzaTeam.Id, DestinazioneId = destinazione.Id, Istante = Istante
            };
            switch (scenario)
            {
                case "inesistente": comando.DipendenteId = Guid.NewGuid(); break;
                case "stesso team":
                    comando.DipendenteId = destinazione.CapogruppoId.Value;
                    comando.ProvenienzaId = destinazione.Id;
                    break;
                case "archiviato": destinazione.DataArchiviazione = DateTimeOffset.UtcNow; break;
                case "ruolo": comando.RuoloSezione = senzaTeam.RuoloPrincipale == Ruolo.Gruista ? Ruolo.Operaio : Ruolo.Gruista; break;
                case "destinazione senza capogruppo": destinazione.CapogruppoId = senzaTeam.Id; break;
                default:
                    comando.DipendenteId = origine.CapogruppoId.Value;
                    comando.ProvenienzaId = origine.Id;
                    comando.Confermata = scenario != "non confermato";
                    if (scenario == "sostituto a chiamata")
                    {
                        var sostituto = origine.Membri.First(m => m.Id != origine.CapogruppoId);
                        sostituto.TipoContratto = TipoContratto.AChiamata;
                        comando.NuovoCapogruppoId = sostituto.Id;
                    }
                    break;
            }
            await db.SaveChangesAsync();
            var avvisi = await db.Avvisi.CountAsync();
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => ServiziDiTest.Team(db).Handle(comando));
            Assert.Null(senzaTeam.TeamId);
            Assert.Equal(avvisi, await db.Avvisi.CountAsync());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task R3_ultimo_membro_archivia_e_undo_ripristina_slot_e_appartenenza(bool sposta)
        {
            using var db = ContestoDiTest.ConSeed(Oggi);
            var servizio = new TeamService(db);
            var team = await db.Team.FindAsync((await servizio.Handle(new CreaTeamCommand
            {
                Nome = "Team ultimo",
                CapogruppoId = db.Dipendenti.First(d => d.TeamId == null && d.TipoContratto == TipoContratto.AContratto).Id
            })).Id);
            var destinazione = TeamSeed(db, "Team 4");
            var barca = db.Barche.First(b => b.Arrivo < b.Partenza);
            var passato = new AssegnazioneTeam { TeamId = team.Id, BarcaId = barca.Id, Data = barca.Arrivo, Slot = Slot.Dalle0Alle6 };
            var futuro = new AssegnazioneTeam { TeamId = team.Id, BarcaId = barca.Id, Data = barca.Partenza, Slot = Slot.Dalle18Alle24 };
            db.AssegnazioniTeam.AddRange(passato, futuro);
            db.AssegnazioniPersone.Add(new AssegnazionePersona
            {
                AssegnazioneTeam = futuro, DipendenteId = team.CapogruppoId.Value, Ruolo = Ruolo.Operaio
            });
            await db.SaveChangesAsync();
            TeamUndoSnapshot undo = null;
            await servizio.Handle(new ModificaAppartenenzaTeamCommand
            {
                DipendenteId = team.CapogruppoId.Value, ProvenienzaId = team.Id,
                DestinazioneId = sposta ? destinazione.Id : null, Confermata = true,
                Istante = RichiesteTempo.InizioSlot(passato.Data, passato.Slot)
            }, s => undo = s);
            Assert.NotNull(team.DataArchiviazione);
            Assert.Equal(sposta ? destinazione.Id : (Guid?)null, team.Capogruppo.TeamId);
            Assert.True(await db.AssegnazioniTeam.AnyAsync(a => a.Id == passato.Id));
            Assert.False(await db.AssegnazioniTeam.AnyAsync(a => a.Id == futuro.Id));
            Assert.Equal(sposta ? 1 : 0, undo.AvvisiId.Count);
            await servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = undo });
            Assert.Null(team.DataArchiviazione);
            Assert.Equal(team.Id, team.Capogruppo.TeamId);
            Assert.True(await db.AssegnazioniPersone.AnyAsync(p => p.AssegnazioneTeamId == futuro.Id && p.DipendenteId == team.CapogruppoId));
        }

        [Fact]
        public async Task R3_due_aggiunte_concorrenti_e_conflitto_undo_dopo_una_modifica()
        {
            var opzioni = ContestoDiTest.Opzioni();
            using var db = ContestoDiTest.ConSeed(opzioni, Oggi);
            using var altro = ContestoDiTest.Apri(opzioni);
            var persona = db.Dipendenti.First(d => d.TeamId == null);
            var primo = TeamSeed(db, "Team 2");
            var secondo = TeamSeed(db, "Team 4");
            TeamUndoSnapshot undo = null;
            async Task<bool> Aggiungi(PortPlannerDbContext contesto, Guid teamId)
            {
                try
                {
                    await new TeamService(contesto).Handle(new ModificaAppartenenzaTeamCommand
                    { DipendenteId = persona.Id, DestinazioneId = teamId, Istante = Istante }, s => undo = s);
                    return true;
                }
                catch (OperazioneNonConsentitaException) { return false; }
            }
            var operazioni = await Task.WhenAll(Task.Run(() => Aggiungi(db, primo.Id)), Task.Run(() => Aggiungi(altro, secondo.Id)));
            Assert.Single(operazioni.Where(x => x));
            using var verifica = ContestoDiTest.Apri(opzioni);
            var modificato = await verifica.Team.SingleAsync(t => t.Id == undo.TeamId);
            await new TeamService(verifica).Handle(new ModificaTeamCommand
            { TeamId = modificato.Id, Nome = "Nome cambiato", CapogruppoId = modificato.CapogruppoId.Value });
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                new TeamService(verifica).Handle(new AnnullaOperazioneTeamCommand { Snapshot = undo }));
        }

        [Fact]
        public async Task R3_undo_di_rimozione_rileva_ritorno_senza_team_dopo_ulteriori_modifiche()
        {
            using var db = ContestoDiTest.ConSeed(Oggi);
            var servizio = new TeamService(db);
            var origine = TeamSeed(db, "Team 2");
            var altro = TeamSeed(db, "Team 4");
            var persona = origine.Membri.First(m => m.Id != origine.CapogruppoId);
            TeamUndoSnapshot undo = null;
            await servizio.Handle(new ModificaAppartenenzaTeamCommand
            { DipendenteId = persona.Id, ProvenienzaId = origine.Id, Confermata = true, Istante = Istante }, s => undo = s);
            await servizio.Handle(new ModificaAppartenenzaTeamCommand
            { DipendenteId = persona.Id, DestinazioneId = altro.Id, Istante = Istante });
            await servizio.Handle(new ModificaAppartenenzaTeamCommand
            { DipendenteId = persona.Id, ProvenienzaId = altro.Id, Confermata = true, Istante = Istante });
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = undo }));
            Assert.Null(persona.TeamId);
        }

        [Fact]
        public async Task R3_lavoratore_a_chiamata_aggiungibile_ma_non_nominabile_capogruppo()
        {
            using var db = ContestoDiTest.ConSeed(Oggi);
            var servizio = ServiziDiTest.Team(db);
            var persona = db.Dipendenti.First(d => d.TeamId == null);
            var team = TeamSeed(db, "Team 2");
            persona.TipoContratto = TipoContratto.AChiamata;
            await db.SaveChangesAsync();
            var candidati = await servizio.Query(new DatiMembriTeamQuery
            {
                DataRiferimento = Oggi,
                Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6)
            });
            Assert.False(candidati.Single(c => c.Id == persona.Id).IdoneoCapogruppo);
            Assert.DoesNotContain(await servizio.Query(new PersoneSenzaTeamQuery()), p => p.Id == persona.Id);
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(new CreaTeamCommand
            { Nome = "Nuovo team", CapogruppoId = persona.Id }));
            await servizio.Handle(new ModificaAppartenenzaTeamCommand
            { DipendenteId = persona.Id, DestinazioneId = team.Id, RuoloSezione = persona.RuoloPrincipale, Istante = Istante });
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(new ModificaTeamCommand
            { TeamId = team.Id, Nome = team.Nome, CapogruppoId = persona.Id }));
            Assert.Equal(team.Id, persona.TeamId);
            Assert.NotEqual(persona.Id, team.CapogruppoId);
        }

        private static PianificazioneService Pianificazione(PortPlannerDbContext db) =>
            ServiziDiTest.Pianificazione(db);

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
            using var context = ContestoDiTest.ConSeed(Oggi);
            var servizio = ServiziDiTest.Team(context);
            async Task<AssenzaDelGiornoDTO> Assenza(int offset) =>
                (await servizio.Query(new ElencoTeamQuery { DataRiferimento = Oggi.AddDays(offset), Istante = IstanteDiProva }))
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
            using var context = ContestoDiTest.ConSeed(Oggi);
            var marta = context.Dipendenti.Single(d => d.Utente.Cognome == "Pini");

            var team = await context.Team.FindAsync((await ServiziDiTest.Team(context).Handle(new CreaTeamCommand
            {
                Nome = "  Team nuovo  ",
                CapogruppoId = marta.Id
            })).Id);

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
            using var context = ContestoDiTest.ConSeed(Oggi);
            var marta = context.Dipendenti.Single(d => d.Utente.Cognome == "Pini");

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => ServiziDiTest.Team(context).Handle(new CreaTeamCommand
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
            using var context = ContestoDiTest.ConSeed(Oggi);
            var servizio = ServiziDiTest.Team(context);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(new CreaTeamCommand
            {
                Nome = "Team non valido",
                CapogruppoId = Guid.Empty
            }));

            var dipendenteGiaAssegnato = context.Dipendenti.First(d => d.TeamId != null);
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(new CreaTeamCommand
            {
                Nome = "Team duplicato",
                CapogruppoId = dipendenteGiaAssegnato.Id
            }));
            Assert.Equal(5, await context.Team.CountAsync());
        }

        [Fact]
        public async Task Modifica_nome_e_capogruppo_solo_tra_i_membri()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 1");
            var nuovoCapogruppo = team.Membri.First(d => d.Id != team.CapogruppoId);

            var aggiornato = await context.Team.FindAsync((await ServiziDiTest.Team(context).Handle(new ModificaTeamCommand
            {
                TeamId = team.Id,
                Nome = "Team aggiornato",
                CapogruppoId = nuovoCapogruppo.Id
            })).Id);

            Assert.Equal("Team aggiornato", aggiornato.Nome);
            Assert.Equal(nuovoCapogruppo.Id, aggiornato.CapogruppoId);
            Assert.Equal(team.Membri.Count, await context.Dipendenti.CountAsync(d => d.TeamId == team.Id));
        }

        [Fact]
        public async Task Rifiuta_capogruppo_che_non_appartiene_al_team()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 1");
            var marta = context.Dipendenti.Single(d => d.Utente.Cognome == "Pini");

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => ServiziDiTest.Team(context).Handle(new ModificaTeamCommand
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
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 1");

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => ServiziDiTest.Team(context).Handle(new ModificaTeamCommand
            {
                TeamId = team.Id,
                Nome = " ",
                CapogruppoId = team.CapogruppoId.Value
            }));

            Assert.Equal("Team 1", context.Team.Single(t => t.Id == team.Id).Nome);
        }

        [Fact]
        public async Task Elenco_calcola_composizione_e_anomalie_alla_data_richiesta()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var teams = await ServiziDiTest.Team(context).Query(new ElencoTeamQuery { DataRiferimento = Oggi, Istante = IstanteDiProva });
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
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 3");
            var id = team.Id;
            var membri = team.Membri.Select(d => d.Id).ToList();
            var istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6);
            var assegnazioni = await context.AssegnazioniTeam.CountAsync(a => a.TeamId == id);
            var barcaGestita = await context.GestioniBarche.SingleAsync(g => g.TeamGestoreId == id);
            Assert.True(assegnazioni > 0);

            var nome = await ServiziDiTest.Team(context).Handle(new EliminaTeamCommand
            {
                TeamId = id,
                Istante = istante
            });

            Assert.Equal("Team 3", nome);
            var archiviato = await context.Team.SingleAsync(t => t.Id == id);
            Assert.Equal(istante, archiviato.DataArchiviazione);
            Assert.Equal(membri.Count, await context.Dipendenti.CountAsync(d => membri.Contains(d.Id)));
            Assert.All(await context.Dipendenti.Where(d => membri.Contains(d.Id)).ToListAsync(), d => Assert.Null(d.TeamId));
            Assert.Empty(await context.AssegnazioniTeam
                .Where(a => a.TeamId == id && (a.Data > Oggi || a.Slot != Slot.Dalle0Alle6))
                .ToListAsync());
            Assert.Null((await context.GestioniBarche.SingleAsync(g => g.BarcaId == barcaGestita.BarcaId)).TeamGestoreId);
        }

        [Fact]
        public async Task Elimina_team_con_richiesta_in_attesa_scaduta_e_ritirata_mantenendo_snapshot_storici()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 3");
            var scaduta = NuovaRichiesta(context, team, StatoRichiesta.InAttesa, Oggi, Slot.Dalle0Alle6);
            var ritirata = NuovaRichiesta(context, team, StatoRichiesta.Ritirata, Oggi.AddDays(2), Slot.Dalle12Alle18);
            context.Richieste.AddRange(scaduta, ritirata);
            await context.SaveChangesAsync();

            await ServiziDiTest.Team(context).Handle(new EliminaTeamCommand
            {
                TeamId = team.Id,
                Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6).AddMinutes(1)
            });

            Assert.False(await context.Team.AnyAsync(t => t.Id == team.Id && t.DataArchiviazione == null));
            Assert.Equal(team.Id, scaduta.TeamRichiedenteIdStorico);
            Assert.Equal("Team 3", scaduta.TeamRichiedenteNomeStorico);
            Assert.Equal(team.Id, ritirata.TeamRichiedenteIdStorico);
            Assert.Null(scaduta.TeamRichiedenteId);
            Assert.Null(ritirata.TeamRichiedenteId);
            Assert.Equal(StatoRichiesta.InAttesa, scaduta.Stato);
            Assert.Equal(StatoRichiesta.Ritirata, ritirata.Stato);

            var dto = await context.Richieste.AsNoTracking()
                .Where(r => r.Id == scaduta.Id)
                .Select(r => new
                {
                    TeamRichiedenteIdStorico = r.TeamRichiedenteIdStorico == Guid.Empty
                        ? (r.TeamRichiedenteId ?? Guid.Empty)
                        : r.TeamRichiedenteIdStorico,
                    TeamRichiedenteNomeStorico = r.TeamRichiedenteNomeStorico
                        ?? (r.TeamRichiedente == null ? null : r.TeamRichiedente.Nome)
                })
                .SingleAsync();
            Assert.Equal(team.Id, dto.TeamRichiedenteIdStorico);
            Assert.Equal("Team 3", dto.TeamRichiedenteNomeStorico);
        }

        [Theory]
        [InlineData(StatoRichiesta.InAttesa)]
        [InlineData(StatoRichiesta.Accettata)]
        [InlineData(StatoRichiesta.Rifiutata)]
        public async Task Elimina_team_bloccato_da_richiesta_futura_ancora_modificabile(StatoRichiesta stato)
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 3");
            context.Richieste.Add(NuovaRichiesta(context, team, stato, Oggi.AddDays(1), Slot.Dalle6Alle12));
            await context.SaveChangesAsync();

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => ServiziDiTest.Team(context).Handle(new EliminaTeamCommand
            {
                TeamId = team.Id,
                Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6)
            }));

            Assert.True(await context.Team.AnyAsync(t => t.Id == team.Id));
            Assert.All(await context.Dipendenti.Where(d => d.TeamId == team.Id).ToListAsync(), d => Assert.Equal(team.Id, d.TeamId));
        }

        [Fact]
        public async Task InAttesa_con_slot_iniziato_resta_in_attesa_nel_database_e_non_blocca()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 3");
            var richiesta = NuovaRichiesta(context, team, StatoRichiesta.InAttesa, Oggi, Slot.Dalle0Alle6);
            context.Richieste.Add(richiesta);
            await context.SaveChangesAsync();

            await ServiziDiTest.Team(context).Handle(new EliminaTeamCommand
            {
                TeamId = team.Id,
                Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6).AddMinutes(1)
            });

            Assert.Equal(StatoRichiesta.InAttesa, richiesta.Stato);
            Assert.Null(richiesta.TeamRichiedenteId);
            Assert.Equal(team.Id, richiesta.TeamRichiedenteIdStorico);
        }

        [Fact]
        public async Task Togliendo_l_ultimo_membro_una_richiesta_scaduta_non_diventa_annullata()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = await context.Team.FindAsync((await ServiziDiTest.Team(context).Handle(new CreaTeamCommand
            {
                Nome = "Team ultimo",
                CapogruppoId = context.Dipendenti.First(d => d.TeamId == null && d.TipoContratto == TipoContratto.AContratto).Id
            })).Id);
            var istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6).AddMinutes(1);
            var richiesta = NuovaRichiesta(context, team, StatoRichiesta.InAttesa, Oggi, Slot.Dalle0Alle6);
            context.Richieste.Add(richiesta);
            await context.SaveChangesAsync();

            await ServiziDiTest.Team(context).Handle(new ModificaAppartenenzaTeamCommand
            {
                DipendenteId = team.CapogruppoId.Value,
                ProvenienzaId = team.Id,
                Confermata = true,
                Istante = istante
            });

            Assert.Equal(StatoRichiesta.InAttesa, richiesta.Stato);
        }

        [Fact]
        public async Task Crea_e_annulla_team_ripristinando_il_capogruppo_senza_team()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var leader = context.Dipendenti.Single(d => d.Utente.Cognome == "Pini");
            var crea = new CreaTeamCommand { Nome = "Team temporaneo", CapogruppoId = leader.Id };
            await ServiziDiTest.Team(context).Handle(crea);

            await ServiziDiTest.Team(context).Handle(new AnnullaOperazioneTeamCommand { Snapshot = crea.Ripristino });

            Assert.Null(leader.TeamId);
            Assert.False(await context.Team.AnyAsync(t => t.Id == crea.Ripristino.TeamId));
        }

        [Fact]
        public async Task Annulla_creazione_rifiutato_se_team_modificato_dopo_creazione()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var leader = context.Dipendenti.Single(d => d.Utente.Cognome == "Pini");
            var servizio = ServiziDiTest.Team(context);
            var crea = new CreaTeamCommand { Nome = "Team temporaneo", CapogruppoId = leader.Id };
            await servizio.Handle(crea);
            await servizio.Handle(new ModificaTeamCommand
            {
                TeamId = crea.Ripristino.TeamId,
                Nome = "Team cambiato",
                CapogruppoId = leader.Id
            });

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = crea.Ripristino }));

            Assert.Equal("Team cambiato", (await context.Team.SingleAsync(t => t.Id == crea.Ripristino.TeamId)).Nome);
            Assert.Equal(crea.Ripristino.TeamId, leader.TeamId);
        }

        [Fact]
        public async Task Annulla_modifica_ripristinando_nome_e_capogruppo()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 1");
            var leaderOriginale = team.CapogruppoId;
            var leaderNuovo = team.Membri.First(m => m.Id != leaderOriginale);
            var comando = new ModificaTeamCommand { TeamId = team.Id, Nome = "Nome temporaneo", CapogruppoId = leaderNuovo.Id };
            var servizio = ServiziDiTest.Team(context);
            await servizio.Handle(comando);

            await servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = comando.Ripristino });

            var ripristinato = await context.Team.SingleAsync(t => t.Id == team.Id);
            Assert.Equal("Team 1", ripristinato.Nome);
            Assert.Equal(leaderOriginale, ripristinato.CapogruppoId);
        }

        [Fact]
        public async Task Annulla_modifica_rifiutato_senza_sovrascrivere_una_modifica_successiva()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 1");
            var leader = team.CapogruppoId;
            var servizio = ServiziDiTest.Team(context);
            var prima = new ModificaTeamCommand { TeamId = team.Id, Nome = "Prima", CapogruppoId = leader.Value };
            await servizio.Handle(prima);
            await servizio.Handle(new ModificaTeamCommand { TeamId = team.Id, Nome = "Seconda", CapogruppoId = leader.Value });

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = prima.Ripristino }));

            Assert.Equal("Seconda", (await context.Team.SingleAsync(t => t.Id == team.Id)).Nome);
        }

        [Fact]
        public async Task Annulla_eliminazione_ripristina_team_membri_barca_slot_persone_e_richieste()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 3");
            var assegnazionePassata = await context.AssegnazioniTeam.Include(a => a.Persone)
                .Where(a => a.TeamId == team.Id && a.Persone.Any())
                .OrderBy(a => a.Data).ThenBy(a => a.Slot)
                .FirstAsync();
            var assegnazioneFutura = await context.AssegnazioniTeam.Include(a => a.Persone)
                .Where(a => a.TeamId == team.Id && a.Data > assegnazionePassata.Data && a.Persone.Any())
                .OrderBy(a => a.Data).ThenBy(a => a.Slot)
                .FirstAsync();
            var dateOriginali = assegnazioneFutura.Persone.ToDictionary(p => p.Id, p => p.AssegnatoIl);
            var personaPassata = assegnazionePassata.Persone.First();
            var richiestaStorica = NuovaRichiesta(context, team, StatoRichiesta.Accettata, assegnazionePassata.Data,
                assegnazionePassata.Slot, personaPassata);
            var richiestaAnnullata = NuovaRichiesta(context, team, StatoRichiesta.Ritirata, assegnazioneFutura.Data,
                assegnazioneFutura.Slot);
            context.Richieste.AddRange(richiestaStorica, richiestaAnnullata);
            await context.SaveChangesAsync();
            var membri = team.Membri.Select(m => m.Id).ToList();
            var istante = RichiesteTempo.InizioSlot(assegnazionePassata.Data, assegnazionePassata.Slot).AddMinutes(1);
            var comando = new EliminaTeamCommand { TeamId = team.Id, Istante = istante };
            var servizio = ServiziDiTest.Team(context);
            await servizio.Handle(comando);

            Assert.Null(richiestaStorica.TeamRichiedenteId);
            Assert.Equal(personaPassata.Id, richiestaStorica.AssegnazionePersonaId);
            Assert.Null(richiestaAnnullata.TeamRichiedenteId);
            Assert.True(await context.AssegnazioniTeam.AnyAsync(a => a.Id == assegnazionePassata.Id));
            Assert.False(await context.AssegnazioniTeam.AnyAsync(a => a.Id == assegnazioneFutura.Id));
            await servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = comando.Ripristino });

            var ripristinato = await context.Team.SingleAsync(t => t.Id == team.Id);
            Assert.Null(ripristinato.DataArchiviazione);
            Assert.Equal(team.Nome, ripristinato.Nome);
            Assert.Equal(team.CapogruppoId, ripristinato.CapogruppoId);
            Assert.All(await context.Dipendenti.Where(d => membri.Contains(d.Id)).ToListAsync(), d => Assert.Equal(team.Id, d.TeamId));
            Assert.True(await context.GestioniBarche.AnyAsync(g => g.TeamGestoreId == team.Id));
            Assert.Single(await context.AssegnazioniTeam.Where(a => a.Id == assegnazionePassata.Id).ToListAsync());
            var futuraRipristinata = await context.AssegnazioniTeam.Include(a => a.Persone)
                .SingleAsync(a => a.Id == assegnazioneFutura.Id);
            Assert.Equal(assegnazioneFutura.Persone.Count, futuraRipristinata.Persone.Count);
            Assert.All(futuraRipristinata.Persone, p => Assert.Equal(dateOriginali[p.Id], p.AssegnatoIl));
            Assert.Equal(team.Id, richiestaStorica.TeamRichiedenteId);
            Assert.Equal(personaPassata.Id, richiestaStorica.AssegnazionePersonaId);
            Assert.Equal(team.Id, richiestaAnnullata.TeamRichiedenteId);
            Assert.Equal(team.Id, richiestaStorica.TeamRichiedenteIdStorico);
            Assert.Equal(team.Nome, richiestaStorica.TeamRichiedenteNomeStorico);
        }

        [Theory]
        [InlineData(StatoRichiesta.InAttesa, true)]
        [InlineData(StatoRichiesta.Accettata, true)]
        [InlineData(StatoRichiesta.Rifiutata, true)]
        [InlineData(StatoRichiesta.Ritirata, false)]
        [InlineData(StatoRichiesta.Annullata, false)]
        public async Task Anteprima_e_comando_concordano_prima_e_all_inizio_dello_slot(StatoRichiesta stato, bool blocca)
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 3");
            var richiesta = NuovaRichiesta(context, team, stato, Oggi, Slot.Dalle6Alle12);
            context.Richieste.Add(richiesta);
            await context.SaveChangesAsync();
            var servizio = ServiziDiTest.Team(context);
            var inizio = RichiesteTempo.InizioSlot(richiesta.Data, richiesta.Slot);
            var prima = new ElencoTeamQuery { DataRiferimento = Oggi, Istante = inizio.AddTicks(-1) };
            var anteprima = (await servizio.Query(prima)).Single(t => t.Id == team.Id);
            Assert.Equal(blocca ? 1 : 0, anteprima.RichiesteBloccanti.Count);
            Assert.Equal(blocca ? 0 : 1, anteprima.NumeroRichiesteStoriche);
            if (blocca)
            {
                var riga = Assert.Single(anteprima.RichiesteBloccanti);
                Assert.Equal(stato, riga.Stato);
                Assert.Equal(richiesta.Data, riga.Data);
                Assert.Equal(richiesta.Slot, riga.Slot);
                await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                    servizio.Handle(new EliminaTeamCommand { TeamId = team.Id, Istante = prima.Istante }));
            }

            prima.Istante = inizio;
            Assert.Empty((await servizio.Query(prima)).Single(t => t.Id == team.Id).RichiesteBloccanti);
            await servizio.Handle(new EliminaTeamCommand { TeamId = team.Id, Istante = inizio });
            Assert.Equal(stato, richiesta.Stato);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Storico_legacy_sopravvive_al_distacco_e_a_un_nuovo_servizio(bool rimuoviSlot)
        {
            var options = ContestoDiTest.Opzioni();
            await using var context = ContestoDiTest.ConSeed(options, Oggi);
            var team = TeamSeed(context, "Team 3");
            var turno = await context.AssegnazioniTeam.Include(a => a.Persone)
                .FirstAsync(a => a.TeamId == team.Id && a.Persone.Any());
            var persona = turno.Persone.First();
            var richiesta = NuovaRichiesta(context, team, StatoRichiesta.Accettata, turno.Data, turno.Slot, persona);
            context.Richieste.Add(richiesta);
            await context.SaveChangesAsync();

            await using (var scrittura = ContestoDiTest.Apri(options))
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
                    await ServiziDiTest.Team(scrittura).Handle(elimina);
                    var ora = DateTimeOffset.UtcNow;
                    var undo = new TeamUndoStore(() => ora);
                    var supervisore = Guid.NewGuid();
                    Assert.True(undo.ProvaRegistra(supervisore, elimina.Ripristino, out var token));
                    ora = ora.AddMilliseconds(TeamUndoStore.DurataTokenMillisecondi);
                    Assert.False(undo.ProvaAcquisisci(token, supervisore, out _));
                }
            }

            await using var lettura = ContestoDiTest.Apri(options);
            var storico = await lettura.Richieste.AsNoTracking()
                .Where(r => r.Id == richiesta.Id)
                .Select(r => new
                {
                    AssegnazionePersonaId = r.AssegnazionePersonaId,
                    AssegnazionePersonaIdStorico = r.AssegnazionePersonaIdStorico ?? r.AssegnazionePersonaId,
                    AssegnazioneDipendenteIdStorico = r.AssegnazionePersonaIdStorico.HasValue
                        ? r.AssegnazioneDipendenteIdStorico
                        : r.AssegnazionePersona == null ? null : r.AssegnazionePersona.DipendenteId,
                    TeamRichiedenteId = r.TeamRichiedenteId,
                    TeamRichiedenteIdStorico = r.TeamRichiedenteIdStorico == Guid.Empty
                        ? (r.TeamRichiedenteId ?? Guid.Empty)
                        : r.TeamRichiedenteIdStorico,
                    TeamRichiedenteNomeStorico = r.TeamRichiedenteNomeStorico
                        ?? (r.TeamRichiedente == null ? null : r.TeamRichiedente.Nome)
                })
                .SingleAsync();
            Assert.Equal(persona.Id, storico.AssegnazionePersonaIdStorico);
            Assert.Equal(persona.DipendenteId, storico.AssegnazioneDipendenteIdStorico);
            if (rimuoviSlot)
            {
                Assert.Null(storico.AssegnazionePersonaId);
                Assert.False(await lettura.AssegnazioniPersone.AnyAsync(p => p.Id == persona.Id));
            }
            else
            {
                // Lo slot già iniziato resta nello storico: il team è archiviato ma l'assegnazione svolta rimane.
                Assert.Equal(persona.Id, storico.AssegnazionePersonaId);
                Assert.Null(storico.TeamRichiedenteId);
                Assert.Equal(team.Id, storico.TeamRichiedenteIdStorico);
                Assert.Equal("Team 3", storico.TeamRichiedenteNomeStorico);
                Assert.True(await lettura.AssegnazioniPersone.AnyAsync(p => p.Id == persona.Id));
            }
        }

        [Theory]
        [InlineData("richiesta")]
        [InlineData("pianificazione")]
        [InlineData("undo")]
        [InlineData("stesso team")]
        public async Task Le_mutazioni_attendono_il_salvataggio_concorrente_sullo_stesso_store(string flusso)
        {
            var pausa = new PausaSalvataggio();
            var options = ContestoDiTest.Opzioni(pausa);
            await using var seed = ContestoDiTest.ConSeed(options, Oggi);
            var team = TeamSeed(seed, "Team 3");
            var turno = await seed.AssegnazioniTeam.FirstAsync(a => a.TeamId == team.Id && a.Data > Oggi);
            var istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6);
            var elimina = new EliminaTeamCommand { TeamId = team.Id, Istante = istante };
            var richiesta = NuovaRichiesta(seed, team, StatoRichiesta.InAttesa, Oggi.AddDays(1), Slot.Dalle6Alle12);
            if (flusso == "richiesta")
            {
                seed.Richieste.Add(richiesta);
                await seed.SaveChangesAsync();
            }
            if (flusso == "undo")
                await ServiziDiTest.Team(seed).Handle(elimina);

            await using var db1 = ContestoDiTest.Apri(options);
            await using var db2 = ContestoDiTest.Apri(options);
            var team1 = ServiziDiTest.Team(db1);
            var team2 = ServiziDiTest.Team(db2);
            pausa.Attiva = true;
            Task primo = flusso switch
            {
                "richiesta" => ServiziDiTest.Richieste(db1).Handle(new RitiraRichiestaCommand
                    { RichiestaId = richiesta.Id, RichiedenteId = richiesta.RichiedenteId.Value, Istante = istante }),
                "pianificazione" => Pianificazione(db1).Handle(new RimuoviTeamCommand
                    { BarcaId = turno.BarcaId, Data = turno.Data, Oggi = turno.Data, Slot = turno.Slot, TeamAttualeId = team.Id }),
                "undo" => team1.Handle(new CreaTeamCommand { Nome = "Altro team", CapogruppoId = team.CapogruppoId.Value }),
                _ => team1.Handle(elimina)
            };
            Task secondo;
            try
            {
                await pausa.Arrivata.Task.WaitAsync(TimeSpan.FromSeconds(10));
                secondo = flusso switch
                {
                    "undo" => Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                        team2.Handle(new AnnullaOperazioneTeamCommand { Snapshot = elimina.Ripristino })),
                    "stesso team" => Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                        team2.Handle(new ModificaTeamCommand { TeamId = team.Id, Nome = "Modificato", CapogruppoId = team.CapogruppoId.Value })),
                    _ => team2.Handle(elimina)
                };
                Assert.False(secondo.IsCompleted);
            }
            finally
            {
                pausa.Prosegui.TrySetResult();
            }
            await Task.WhenAll(primo, secondo).WaitAsync(TimeSpan.FromSeconds(10));

            await using var lettura = ContestoDiTest.Apri(options);
            Assert.False(await lettura.Team.AnyAsync(t => t.Id == team.Id && t.DataArchiviazione == null));
            Assert.False(await lettura.AssegnazioniTeam.AnyAsync(a => a.TeamId == team.Id && a.Data > Oggi));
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
            var options = ContestoDiTest.Opzioni(guasto);
            await using var seed = ContestoDiTest.ConSeed(options, Oggi);
            var team = TeamSeed(seed, "Team 3");
            var elimina = new EliminaTeamCommand
            {
                TeamId = team.Id, Istante = RichiesteTempo.InizioSlot(Oggi.AddDays(10), Slot.Dalle0Alle6)
            };
            await ServiziDiTest.Team(seed).Handle(elimina);
            guasto.TeamDuplicatoId = TeamSeed(seed, "Team 2").Id;
            guasto.Attivo = true;

            await using var scrittura = ContestoDiTest.Apri(options);
            var errore = await Assert.ThrowsAsync<ScritturaUndoTeamException>(() =>
                ServiziDiTest.Team(scrittura).Handle(new AnnullaOperazioneTeamCommand { Snapshot = elimina.Ripristino }));
            Assert.Equal(atteso, errore.Esito);
            Assert.NotNull(errore.InnerException);

            await using var lettura = ContestoDiTest.Apri(options);
            Assert.Equal(atteso == EsitoErroreUndoTeam.RipristinoApplicato,
                await lettura.Team.AnyAsync(t => t.Id == team.Id && t.DataArchiviazione == null));
            Assert.Equal(atteso != EsitoErroreUndoTeam.StatoInvariato,
                await lettura.AssegnazioniTeam.AnyAsync(a => a.TeamId == team.Id && a.Data > Oggi.AddDays(10)));
            var teamCapogruppo = await lettura.Dipendenti.Where(d => d.Id == team.CapogruppoId)
                .Select(d => d.TeamId).SingleAsync();
            Assert.Equal(atteso == EsitoErroreUndoTeam.RipristinoApplicato ? team.Id : (Guid?)null, teamCapogruppo);
            if (atteso == EsitoErroreUndoTeam.StatoInvariato)
            {
                guasto.Attivo = false;
                await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                    ServiziDiTest.Team(lettura).Handle(new AnnullaOperazioneTeamCommand { Snapshot = elimina.Ripristino }));
                Assert.False(await lettura.Team.AnyAsync(t => t.Id == team.Id && t.DataArchiviazione == null));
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
            var options = ContestoDiTest.Opzioni(pausa);
            await using var seed = ContestoDiTest.ConSeed(options, Oggi);
            var team = TeamSeed(seed, "Team 3");
            var ora = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6);
            var store = new TeamUndoStore(() => ora);
            var proprietario = Guid.NewGuid();
            var prima = new ModificaTeamCommand { TeamId = team.Id, CapogruppoId = team.CapogruppoId.Value, Nome = "B" };
            await new TeamService(seed).Handle(prima);
            Assert.True(store.ProvaRegistra(proprietario, prima.Ripristino, out var vecchioToken));
            Assert.True(store.MillisecondiRimanenti(vecchioToken, proprietario) > 0);

            await using var modifiche = ContestoDiTest.Apri(options);
            await using var undo = ContestoDiTest.Apri(options);
            string ultimoToken = null;
            pausa.Attiva = true;
            var scrittura = new TeamService(modifiche).Handle(
                new ModificaTeamCommand { TeamId = team.Id, CapogruppoId = team.CapogruppoId.Value, Nome = "C" },
                snapshot => Assert.True(store.ProvaRegistra(proprietario, snapshot, out ultimoToken)));

            TeamUndoLease lease = null;
            var haAcquisito = false;
            Task<bool> annulla;
            try
            {
                await pausa.Arrivata.Task.WaitAsync(TimeSpan.FromSeconds(10));
                annulla = new TeamService(undo).AnnullaConToken(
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
            var options = ContestoDiTest.Opzioni();
            await using var seed = ContestoDiTest.ConSeed(options, Oggi);
            var team = TeamSeed(seed, "Team 3");
            var ora = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6);
            var store = new TeamUndoStore(() => ora);
            var proprietario = Guid.NewGuid();
            string primoToken = null, intermedioToken = null, ultimoToken = null;
            await new TeamService(seed).Handle(
                new ModificaTeamCommand { TeamId = team.Id, CapogruppoId = team.CapogruppoId.Value, Nome = "B" },
                s => Assert.True(store.ProvaRegistra(proprietario, s, out primoToken)));
            Assert.True(store.ProvaAcquisisci(primoToken, proprietario, out var vecchioLease));

            await using var intermedia = ContestoDiTest.Apri(options);
            await using var ultima = ContestoDiTest.Apri(options);
            Task<EsitoTeamDTO> seconda = null;
            var ordine = new List<string>();
            await new TeamService(intermedia).Handle(
                new ModificaTeamCommand { TeamId = team.Id, CapogruppoId = team.CapogruppoId.Value, Nome = "C" }, snapshot =>
                {
                    seconda = new TeamService(ultima).Handle(
                        new ModificaTeamCommand { TeamId = team.Id, CapogruppoId = team.CapogruppoId.Value, Nome = "B" }, s =>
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
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                new TeamService(seed).Handle(new AnnullaOperazioneTeamCommand { Snapshot = vecchioLease.Snapshot }));
            await using var lettura = ContestoDiTest.Apri(options);
            var servizio = new TeamService(lettura);
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = vecchioLease.Snapshot }));
            Assert.Equal("B", await lettura.Team.Where(t => t.Id == team.Id).Select(t => t.Nome).SingleAsync());
            Assert.True(store.ProvaAcquisisci(ultimoToken, proprietario, out var ultimoLease));
            await servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = ultimoLease.Snapshot });
            Assert.Equal("C", await lettura.Team.Where(t => t.Id == team.Id).Select(t => t.Nome).SingleAsync());
        }

        [Fact]
        public async Task Elimina_e_undo_conservano_lo_storico_legacy_con_assegnazione_assente()
        {
            var options = ContestoDiTest.Opzioni();
            await using var seed = ContestoDiTest.ConSeed(options, Oggi);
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
            await using (var db = ContestoDiTest.Apri(options))
                await ServiziDiTest.Team(db).Handle(elimina);
            await using (var db = ContestoDiTest.Apri(options))
            {
                await ServiziDiTest.Team(db).Handle(new AnnullaOperazioneTeamCommand { Snapshot = elimina.Ripristino });
                var ripristinata = await db.Richieste.AsNoTracking().SingleAsync(r => r.Id == legacy.Id);
                Assert.Equal(team.Id, ripristinata.TeamRichiedenteId);
                Assert.Null(ripristinata.AssegnazionePersonaId);
                Assert.Equal(idMancante, ripristinata.AssegnazionePersonaIdStorico);
            }
            // Un nuovo distacco mantiene lo stesso storico.
            await using (var db = ContestoDiTest.Apri(options))
                await ServiziDiTest.Team(db).Handle(elimina);

            await using var lettura = ContestoDiTest.Apri(options);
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
            var options = ContestoDiTest.Opzioni();
            await using var seed = ContestoDiTest.ConSeed(options, Oggi);
            var teamId = TeamSeed(seed, "Team 3").Id;
            var altroTeamId = TeamSeed(seed, "Team 1").Id;
            var barcaId = await seed.Barche.Where(b => b.Nome == "Barca A").Select(b => b.Id).SingleAsync();
            var data = Oggi.AddDays(1);
            const Slot slot = Slot.Dalle12Alle18;
            var originale = await seed.AssegnazioniTeam.SingleAsync(a => a.BarcaId == barcaId
                && a.Data == data && a.Slot == slot && a.TeamId == teamId);
            var ora = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6);
            var store = new TeamUndoStore(() => ora);
            var supervisore = Guid.NewGuid();
            var elimina = new EliminaTeamCommand { TeamId = teamId, Istante = ora };
            string token = null;
            await new TeamService(seed).Handle(elimina,
                snapshot => Assert.True(store.ProvaRegistra(supervisore, snapshot, out token)));

            await using (var dbPiano = ContestoDiTest.Apri(options))
            {
                var piano = Pianificazione(dbPiano);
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

            await using var dbUndo = ContestoDiTest.Apri(options);
            var servizio = new TeamService(dbUndo);
            TeamUndoLease lease = null;
            Task<bool> Annulla() => servizio.AnnullaConToken(
                () => store.ProvaAcquisisci(token, supervisore, out lease) ? lease.Snapshot : null,
                () => store.Completa(lease));
            if (ripristina)
                Assert.True(await Annulla());
            else
                await Assert.ThrowsAsync<OperazioneNonConsentitaException>(Annulla);

            await using var lettura = ContestoDiTest.Apri(options);
            Assert.Equal(ripristina, await lettura.Team.AnyAsync(t => t.Id == teamId && t.DataArchiviazione == null));
            var turno = await lettura.AssegnazioniTeam.SingleOrDefaultAsync(a => a.BarcaId == barcaId && a.Data == data && a.Slot == slot);
            if (ripristina)
                Assert.Equal(originale.Id, turno.Id);
            else if (scenario == "occupato")
                Assert.Equal(altroTeamId, turno.TeamId);
            else
                Assert.Null(turno);
        }

        [Fact]
        public Task Undo_in_attesa_della_pianificazione_vede_la_versione_salvata_sullo_stesso_gate() =>
            // Le continuazioni del salvataggio e dell'Undo non devono attendere il worker di xUnit.
            Task.Run(VerificaUndoInAttesaDellaPianificazione);

        private static async Task VerificaUndoInAttesaDellaPianificazione()
        {
            var pausa = new PausaSalvataggio();
            var options = ContestoDiTest.Opzioni(pausa);
            await using var seed = ContestoDiTest.ConSeed(options, Oggi);
            var teamId = TeamSeed(seed, "Team 3").Id;
            var altroTeamId = TeamSeed(seed, "Team 1").Id;
            var turno = await seed.AssegnazioniTeam.FirstAsync(a => a.TeamId == teamId && a.Data > Oggi);
            var ora = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6);
            var store = new TeamUndoStore(() => ora);
            var supervisore = Guid.NewGuid();
            string token = null;
            await new TeamService(seed).Handle(new EliminaTeamCommand { TeamId = teamId, Istante = ora },
                snapshot => Assert.True(store.ProvaRegistra(supervisore, snapshot, out token)));

            await using var dbPiano = ContestoDiTest.Apri(options);
            await using var dbUndo = ContestoDiTest.Apri(options);
            pausa.Attiva = true;
            var pianifica = Pianificazione(dbPiano).Handle(new AssegnaTeamCommand
            {
                BarcaId = turno.BarcaId, Data = turno.Data, Slot = turno.Slot, Oggi = turno.Data, TeamId = altroTeamId
            });
            TeamUndoLease lease = null;
            Task<OperazioneNonConsentitaException> annulla = null;
            var controlliPrimaDelSalvataggioSuperati = false;
            try
            {
                await pausa.Arrivata.Task.WaitAsync(TimeSpan.FromSeconds(10));
                annulla = Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => new TeamService(dbUndo).AnnullaConToken(
                    () => store.ProvaAcquisisci(token, supervisore, out lease) ? lease.Snapshot : null,
                    () => store.Completa(lease)));
                Assert.False(annulla.IsCompleted);
                Assert.Null(lease);
                controlliPrimaDelSalvataggioSuperati = true;
            }
            finally
            {
                pausa.Prosegui.TrySetResult();
                try
                {
                    await Task.WhenAll(pianifica, annulla ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(10));
                }
                catch when (!controlliPrimaDelSalvataggioSuperati)
                {
                    // L'errore dei controlli precedenti ha la precedenza sugli errori emersi durante la chiusura.
                }
            }
            Assert.Contains("slot è stato modificato", (await annulla).Message);
            await using var lettura = ContestoDiTest.Apri(options);
            Assert.False(await lettura.Team.AnyAsync(t => t.Id == teamId && t.DataArchiviazione == null));
            Assert.Equal(altroTeamId, await lettura.AssegnazioniTeam
                .Where(a => a.BarcaId == turno.BarcaId && a.Data == turno.Data && a.Slot == turno.Slot)
                .Select(a => a.TeamId).SingleAsync());
        }

        [Theory]
        [InlineData("prima della scrittura", false)]
        [InlineData("slot estraneo", true)]
        [InlineData("scrittura parziale", false)]
        [InlineData("indeterminato", false)]
        [InlineData("riuscito", false)]
        [InlineData("senza effetti", true)]
        [InlineData("ABA", false)]
        public async Task La_versione_riflette_lo_stato_persistito_prima_di_usare_il_token(string scenario, bool undoRiesce)
        {
            var guasto = new GuastoAssegnazione(scenario);
            using var cache = ContestoDiTest.ConCacheIsolata(guasto);
            var options = cache.Opzioni;
            guasto.Opzioni = options;
            await using var seed = ContestoDiTest.ConSeed(options, Oggi);
            var teamId = TeamSeed(seed, "Team 3").Id;
            var altroTeamId = TeamSeed(seed, "Team 1").Id;
            var barcaId = await seed.Barche.Where(b => b.Nome == "Barca A").Select(b => b.Id).SingleAsync();
            var data = Oggi.AddDays(1);
            const Slot slot = Slot.Dalle12Alle18;
            var originale = await seed.AssegnazioniTeam.SingleAsync(a => a.BarcaId == barcaId && a.Data == data && a.Slot == slot);
            Assert.Equal(teamId, originale.TeamId);
            var ora = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6);
            var store = new TeamUndoStore(() => ora);
            var supervisore = Guid.NewGuid();
            var elimina = new EliminaTeamCommand { TeamId = teamId, Istante = ora };
            string token = null;
            await new TeamService(seed).Handle(elimina,
                snapshot => Assert.True(store.ProvaRegistra(supervisore, snapshot, out token)));
            var versioneEliminazione = elimina.Ripristino.Assegnazioni.Single(a => a.Id == originale.Id).VersioneDopoEliminazione;
            Assert.True(versioneEliminazione > 0);

            await using var dbPiano = ContestoDiTest.Apri(options);
            var piano = Pianificazione(dbPiano);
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

            await using var dbUndo = ContestoDiTest.Apri(options);
            var servizio = new TeamService(dbUndo);
            TeamUndoLease lease = null;
            Task<bool> Annulla() => servizio.AnnullaConToken(
                () => store.ProvaAcquisisci(token, supervisore, out lease) ? lease.Snapshot : null,
                () => store.Completa(lease));
            if (undoRiesce)
                Assert.True(await Annulla());
            else
                Assert.Contains("slot è stato modificato", (await Assert.ThrowsAsync<OperazioneNonConsentitaException>(Annulla)).Message);

            await using var lettura = ContestoDiTest.Apri(options);
            Assert.Equal(undoRiesce, await lettura.Team.AnyAsync(t => t.Id == teamId && t.DataArchiviazione == null));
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
            await using var db = ContestoDiTest.Apri(options);
            var turni = await db.AssegnazioniTeam.AsNoTracking().OrderBy(a => a.Id)
                .Select(a => new { a.Id, a.TeamId, a.BarcaId, a.Data, a.Slot, a.Origine }).ToArrayAsync();
            var persone = await db.AssegnazioniPersone.AsNoTracking().OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.AssegnazioneTeamId, p.DipendenteId, p.Ruolo, p.NonSvolto, p.AssegnatoIl }).ToArrayAsync();
            var blocchi = await db.SlotNonLavorativi.AsNoTracking().OrderBy(s => s.BarcaId).ThenBy(s => s.Data).ThenBy(s => s.Slot)
                .Select(s => new { s.BarcaId, s.Data, s.Slot }).ToArrayAsync();
            var membri = await db.Dipendenti.AsNoTracking().OrderBy(d => d.Id).Select(d => new { d.Id, d.TeamId }).ToArrayAsync();
            return (turni, persone, blocchi, membri);
        }

        private sealed class GuastoAssegnazione(string scenario) : SaveChangesInterceptor
        {
            public DbContextOptions<PortPlannerDbContext> Opzioni { get; set; }
            public bool Attivo { get; set; }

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
                    await using var parziale = ContestoDiTest.Apri(Opzioni);
                    // Il provider di prova applica il turno, poi simula il guasto prima di scrivere le persone.
                    parziale.AssegnazioniTeam.Add(new AssegnazioneTeam
                    {
                        Id = nuovo.Id, TeamId = nuovo.TeamId, BarcaId = nuovo.BarcaId,
                        Data = nuovo.Data, Slot = nuovo.Slot, Origine = nuovo.Origine
                    });
                    await parziale.SaveChangesAsync(cancellationToken);
                }
                throw new DbUpdateException("Guasto di persistenza simulato.");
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
            var options = ContestoDiTest.Opzioni();
            await using var seed = ContestoDiTest.ConSeed(options, Oggi);
            var team = TeamSeed(seed, "Team 3");
            var turno = await seed.AssegnazioniTeam.Include(a => a.Persone)
                .FirstAsync(a => a.TeamId == team.Id && a.Data > Oggi && a.Persone.Any());
            var dipendenteId = turno.Persone.First().DipendenteId;
            var elimina = new EliminaTeamCommand
            {
                TeamId = team.Id, Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6)
            };
            await ServiziDiTest.Team(seed).Handle(elimina);
            var barca = await seed.Barche.FirstAsync(b => b.Id != turno.BarcaId);
            var altroTeam = TeamSeed(seed, "Team 2");
            seed.AssegnazioniTeam.Add(new AssegnazioneTeam
            {
                BarcaId = barca.Id, TeamId = altroTeam.Id, Data = turno.Data, Slot = turno.Slot,
                Persone = new List<AssegnazionePersona> { new() { DipendenteId = dipendenteId, Ruolo = Ruolo.Operaio } }
            });
            await seed.SaveChangesAsync();

            await using var undo = ContestoDiTest.Apri(options);
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Team(undo).Handle(new AnnullaOperazioneTeamCommand { Snapshot = elimina.Ripristino }));
            Assert.False(await undo.Team.AnyAsync(t => t.Id == team.Id && t.DataArchiviazione == null));
            Assert.True(await undo.AssegnazioniPersone.AnyAsync(p => p.DipendenteId == dipendenteId
                && p.AssegnazioneTeam.BarcaId == barca.Id && p.AssegnazioneTeam.Data == turno.Data
                && p.AssegnazioneTeam.Slot == turno.Slot));
        }

        [Fact]
        public async Task Annulla_eliminazione_conflittuale_non_ripristina_parzialmente()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 3");
            var leader = team.CapogruppoId;
            var comando = new EliminaTeamCommand
            {
                TeamId = team.Id,
                Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6)
            };
            var servizio = ServiziDiTest.Team(context);
            await servizio.Handle(comando);
            var secondoTeam = await servizio.Handle(new CreaTeamCommand { Nome = "Altro team", CapogruppoId = leader.Value });

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(new AnnullaOperazioneTeamCommand { Snapshot = comando.Ripristino }));

            Assert.False(await context.Team.AnyAsync(t => t.Id == team.Id && t.DataArchiviazione == null));
            Assert.True(await context.Team.AnyAsync(t => t.Id == secondoTeam.Id));
            Assert.Equal(secondoTeam.Id, (await context.Dipendenti.SingleAsync(d => d.Id == leader)).TeamId);
            Assert.Empty(await context.AssegnazioniTeam.Where(a => a.TeamId == team.Id && a.Data > Oggi).ToListAsync());
            Assert.DoesNotContain(await context.GestioniBarche.ToListAsync(), g => g.TeamGestoreId == team.Id);
        }

        [Fact]
        public async Task Archiviazione_team_con_soli_turni_passati_conserva_tutto_lo_storico()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 3");
            var inizio = await context.AssegnazioniTeam.Where(a => a.TeamId == team.Id)
                .MaxAsync(a => a.Data);
            var istante = RichiesteTempo.InizioSlot(inizio.AddDays(1), Slot.Dalle0Alle6);
            var turniPrima = await context.AssegnazioniTeam.Where(a => a.TeamId == team.Id).CountAsync();
            var personePrima = await context.AssegnazioniPersone.Where(p => p.AssegnazioneTeam.TeamId == team.Id).CountAsync();

            var comando = new EliminaTeamCommand { TeamId = team.Id, Istante = istante };
            await ServiziDiTest.Team(context).Handle(comando);

            Assert.Empty(comando.Ripristino.Assegnazioni);
            Assert.Equal(turniPrima, await context.AssegnazioniTeam.Where(a => a.TeamId == team.Id).CountAsync());
            Assert.Equal(personePrima, await context.AssegnazioniPersone.Where(p => p.AssegnazioneTeam.TeamId == team.Id).CountAsync());
            Assert.NotNull((await context.Team.SingleAsync(t => t.Id == team.Id)).DataArchiviazione);
        }

        [Fact]
        public async Task Archiviazione_team_con_soli_turni_futuri_li_libera_tutti()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var leader = context.Dipendenti.Single(d => d.Utente.Cognome == "Pini");
            var servizio = ServiziDiTest.Team(context);
            var creato = await servizio.Handle(new CreaTeamCommand { Nome = "Team Futuro", CapogruppoId = leader.Id });
            var barca = await context.Barche.FirstAsync(b => b.Nome == "Barca G");
            var istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6);
            var slotLibero = Enum.GetValues<Slot>().First(s =>
                !context.AssegnazioniTeam.Any(a => a.BarcaId == barca.Id && a.Data == barca.Arrivo && a.Slot == s));
            await Pianificazione(context).Handle(new AssegnaTeamCommand
            {
                BarcaId = barca.Id, Data = barca.Arrivo, Slot = slotLibero,
                TeamId = creato.Id, Oggi = Oggi, Istante = istante
            });

            var comando = new EliminaTeamCommand { TeamId = creato.Id, Istante = istante };
            await servizio.Handle(comando);

            Assert.Single(comando.Ripristino.Assegnazioni);
            Assert.Empty(await context.AssegnazioniTeam.Where(a => a.TeamId == creato.Id).ToListAsync());
            Assert.NotNull((await context.Team.SingleAsync(t => t.Id == creato.Id)).DataArchiviazione);
        }

        [Fact]
        public async Task Archiviazione_distingue_slot_di_oggi_gia_iniziati_da_quelli_futuri()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var leader = context.Dipendenti.Single(d => d.Utente.Cognome == "Pini");
            var team = await ServiziDiTest.Team(context).Handle(new CreaTeamCommand { Nome = "Team Misto", CapogruppoId = leader.Id });
            var barca = await context.Barche.SingleAsync(b => b.Nome == "Barca B");
            context.AssegnazioniTeam.AddRange(
                new AssegnazioneTeam
                {
                    BarcaId = barca.Id, Data = Oggi, Slot = Slot.Dalle0Alle6, TeamId = team.Id,
                    Persone = { new AssegnazionePersona { DipendenteId = leader.Id, Ruolo = Ruolo.Operaio, NonSvolto = true } }
                },
                new AssegnazioneTeam
                {
                    BarcaId = barca.Id, Data = Oggi, Slot = Slot.Dalle6Alle12, TeamId = team.Id,
                    Persone = { new AssegnazionePersona { DipendenteId = leader.Id, Ruolo = Ruolo.Operaio } }
                },
                new AssegnazioneTeam
                {
                    BarcaId = barca.Id, Data = Oggi, Slot = Slot.Dalle12Alle18, TeamId = team.Id,
                    Persone = { new AssegnazionePersona { DipendenteId = leader.Id, Ruolo = Ruolo.Operaio } }
                });
            await context.SaveChangesAsync();

            // Esattamente all'inizio dello slot 6-12: 0-6 e 6-12 sono già iniziati (conservati), 12-18 è futuro (liberato).
            var istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle6Alle12);
            var anteprima = (await ServiziDiTest.Team(context).Query(new ElencoTeamQuery { DataRiferimento = Oggi, Istante = istante }))
                .Single(t => t.Id == team.Id);
            Assert.Equal(1, anteprima.NumeroAssegnazioni);
            Assert.Equal(2, anteprima.NumeroAssegnazioniStoriche);

            var elimina = new EliminaTeamCommand { TeamId = team.Id, Istante = istante };
            await ServiziDiTest.Team(context).Handle(elimina);

            var rimasti = await context.AssegnazioniTeam.Include(a => a.Persone)
                .Where(a => a.TeamId == team.Id).OrderBy(a => a.Slot).ToListAsync();
            Assert.Equal(new[] { Slot.Dalle0Alle6, Slot.Dalle6Alle12 }, rimasti.Select(a => a.Slot));
            Assert.True(rimasti[0].Persone.Single().NonSvolto);
            Assert.Single(elimina.Ripristino.Assegnazioni);
            Assert.Equal(Slot.Dalle12Alle18, elimina.Ripristino.Assegnazioni[0].Slot);
        }

        [Fact]
        public async Task Team_archiviato_rifiuta_seconda_eliminazione_e_modifica()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 3");
            var servizio = ServiziDiTest.Team(context);
            await servizio.Handle(new EliminaTeamCommand
            {
                TeamId = team.Id, Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6)
            });

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(new EliminaTeamCommand
            {
                TeamId = team.Id, Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6)
            }));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(new ModificaTeamCommand
            {
                TeamId = team.Id, Nome = "Nuovo nome", CapogruppoId = team.CapogruppoId.Value
            }));
        }

        [Fact]
        public async Task Archiviazione_conserva_ore_e_straordinari_dei_lavoratori()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 3");
            var dipendente = team.Membri.First(m => m.TipoContratto == TipoContratto.AContratto);
            var barca = await context.Barche.SingleAsync(b => b.Nome == "Barca B");
            // Aggiunge turni già svolti nella stessa settimana (lunedì–domenica) per produrre straordinario.
            var dataBase = Oggi.AddDays(-7).InizioSettimana();
            foreach (var giorno in Enumerable.Range(0, 7))
            {
                context.AssegnazioniTeam.Add(new AssegnazioneTeam
                {
                    BarcaId = barca.Id, Data = dataBase.AddDays(giorno), Slot = Slot.Dalle6Alle12, TeamId = team.Id,
                    Persone = { new AssegnazionePersona { DipendenteId = dipendente.Id, Ruolo = dipendente.RuoloPrincipale } }
                });
            }
            await context.SaveChangesAsync();

            var istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6);
            var oreFuture = await context.AssegnazioniPersone
                .Where(p => p.DipendenteId == dipendente.Id && !p.NonSvolto)
                .Select(p => new { p.AssegnazioneTeam.Data, p.AssegnazioneTeam.Slot })
                .ToListAsync();
            var futureCount = oreFuture.Where(t => RichiesteTempo.InizioSlot(t.Data, t.Slot) > istante)
                .Select(t => (t.Data, t.Slot)).Distinct().Count() * SlotExtensions.OreDiUnoSlot;
            var validazione = ServiziDiTest.Validazione(context);
            var prima = await validazione.Query(new RiepilogoOreQuery { DipendenteId = dipendente.Id, Data = dataBase, Istante = istante });
            Assert.Equal(42, prima.OreSettimana);
            Assert.True(prima.StraordinariAnno > 0);

            await ServiziDiTest.Team(context).Handle(new EliminaTeamCommand { TeamId = team.Id, Istante = istante });

            var dopo = await validazione.Query(new RiepilogoOreQuery { DipendenteId = dipendente.Id, Data = dataBase, Istante = istante });
            Assert.Equal(prima.OreSettimana, dopo.OreSettimana);
            Assert.Equal(prima.OreAnno - futureCount, dopo.OreAnno);
            Assert.Equal(42, dopo.OreAnno);
            Assert.Equal(prima.StraordinariAnno, dopo.StraordinariAnno);
            Assert.Equal(prima.StraordinariPerMese, dopo.StraordinariPerMese);
        }

        [Fact]
        public async Task Team_archiviato_resta_leggibile_nello_storico_2_0_e_2_1_ma_non_e_modificabile_ne_operativo()
        {
            using var context = ContestoDiTest.ConSeed(Oggi);
            var team = TeamSeed(context, "Team 3");
            var altroTeam = TeamSeed(context, "Team 1");
            var capogruppoEmail = context.Utenti.Single(u => u.Dipendente.Id == team.CapogruppoId).Email;
            var turnoOggiIniziato = await context.AssegnazioniTeam.Include(a => a.Persone)
                .Where(a => a.TeamId == team.Id && a.Persone.Any())
                .OrderBy(a => a.Data).ThenBy(a => a.Slot)
                .FirstAsync();
            var turnoFuturo = await context.AssegnazioniTeam
                .Where(a => a.TeamId == team.Id && a.Data > turnoOggiIniziato.Data)
                .OrderBy(a => a.Data).ThenBy(a => a.Slot)
                .FirstAsync();
            var personaId = turnoOggiIniziato.Persone.First().DipendenteId;
            var altroLavoratore = context.Dipendenti.Single(d => d.Utente.Cognome == "Pini");
            var istante = RichiesteTempo.InizioSlot(turnoOggiIniziato.Data, turnoOggiIniziato.Slot).AddMinutes(1);
            var oggiDelTurno = turnoOggiIniziato.Data;

            await ServiziDiTest.Team(context).Handle(new EliminaTeamCommand { TeamId = team.Id, Istante = istante });

            // Escluso da elenco Team, Anagrafica, profilo Capogruppo e Avvisi.
            var elenco = await ServiziDiTest.Team(context).Query(new ElencoTeamQuery { DataRiferimento = Oggi, Istante = istante });
            Assert.DoesNotContain(elenco, t => t.Id == team.Id);
            Assert.Contains(await ServiziDiTest.Team(context).Query(new PersoneSenzaTeamQuery()), p => p.Id == team.CapogruppoId);

            var anagrafica = await ServiziDiTest.Anagrafica(context)
                .Query(new ElencoDipendentiQuery { Oggi = Oggi });
            Assert.DoesNotContain(anagrafica.TeamDisponibili, t => t.Id == team.Id);

            var login = await ServiziDiTest.Shared(context).Query(new CheckLoginCredentialsQuery
                { Email = capogruppoEmail, Password = DataGenerator.PasswordDiProva });
            Assert.Equal(Profilo.Dipendente, login.Profilo);
            Assert.Null(login.TeamId);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => ServiziDiTest.Avvisi(context).Handle(new CreaAvvisoCommand
            {
                CapogruppoId = team.CapogruppoId.Value, Tipo = TipoAvvisoInformativo.TeamInseritoInBarcaGestita,
                Titolo = "Titolo", Data = istante
            }));

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => ServiziDiTest.Richieste(context).Handle(new CreaRichiestaCommand
            {
                DipendenteId = altroLavoratore.Id, BarcaId = turnoFuturo.BarcaId,
                Data = turnoFuturo.Data, Slot = turnoFuturo.Slot, Ruolo = Ruolo.Operaio,
                TeamRichiedenteId = team.Id,
                RichiedenteId = context.Utenti.Single(u => u.IsSupervisore).Id,
                Istante = istante
            }));

            // Storico leggibile in 2.0 e 2.1, ma non modificabile; slot futuro liberato e riassegnabile.
            var piano = Pianificazione(context);
            var dettaglio = await piano.Query(new DettaglioGiornoQuery
                { BarcaId = turnoOggiIniziato.BarcaId, Data = turnoOggiIniziato.Data, Istante = istante });
            Assert.DoesNotContain(dettaglio.Team, t => t.Id == team.Id);
            var slotStorico = dettaglio.Slot.Single(s => s.Slot == turnoOggiIniziato.Slot);
            Assert.Equal("Team 3", slotStorico.Turno.Team.Nome);
            Assert.True(slotStorico.Turno.Team.Archiviato);

            var gestioneSlot = await piano.Query(new GestioneSlotQuery
                { BarcaId = turnoOggiIniziato.BarcaId, Data = turnoOggiIniziato.Data, Slot = turnoOggiIniziato.Slot });
            Assert.Equal("Team 3", gestioneSlot.TeamNome);
            Assert.True(gestioneSlot.TeamArchiviato);
            Assert.Null(await piano.Query(new CandidatiSlotQuery
                { BarcaId = turnoOggiIniziato.BarcaId, Data = turnoOggiIniziato.Data, Slot = turnoOggiIniziato.Slot, Ruolo = Ruolo.Operaio, Istante = istante }));

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => piano.Handle(new RimuoviTeamCommand
            {
                BarcaId = turnoOggiIniziato.BarcaId, Data = turnoOggiIniziato.Data, Slot = turnoOggiIniziato.Slot,
                TeamAttualeId = team.Id, Oggi = oggiDelTurno, Istante = istante
            }));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => piano.Handle(new RimuoviPersonaCommand
            {
                BarcaId = turnoOggiIniziato.BarcaId, Data = turnoOggiIniziato.Data, Slot = turnoOggiIniziato.Slot,
                TeamAttualeId = team.Id, DipendenteId = personaId, Oggi = oggiDelTurno, Istante = istante
            }));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => piano.Handle(new AssegnaTeamCommand
            {
                BarcaId = turnoFuturo.BarcaId, Data = turnoFuturo.Data, Slot = turnoFuturo.Slot,
                TeamId = team.Id, Oggi = oggiDelTurno, Istante = istante
            }));

            await piano.Handle(new AssegnaTeamCommand
            {
                BarcaId = turnoFuturo.BarcaId, Data = turnoFuturo.Data, Slot = turnoFuturo.Slot,
                TeamId = altroTeam.Id, Oggi = oggiDelTurno, Istante = istante
            });
            Assert.Equal(altroTeam.Id, (await context.AssegnazioniTeam.SingleAsync(a =>
                a.BarcaId == turnoFuturo.BarcaId && a.Data == turnoFuturo.Data && a.Slot == turnoFuturo.Slot)).TeamId);
        }

        [Fact]
        public async Task Undo_archiviazione_riattiva_team_senza_duplicare_turni_passati_e_rispetta_aba_solo_sui_futuri()
        {
            var options = ContestoDiTest.Opzioni();
            await using var seed = ContestoDiTest.ConSeed(options, Oggi);
            var team = TeamSeed(seed, "Team 3");
            var altroTeamId = TeamSeed(seed, "Team 1").Id;
            var capogruppoEmail = seed.Utenti.Single(u => u.Dipendente.Id == team.CapogruppoId).Email;
            var passato = await seed.AssegnazioniTeam.Include(a => a.Persone)
                .Where(a => a.TeamId == team.Id && a.Persone.Any())
                .OrderBy(a => a.Data).ThenBy(a => a.Slot)
                .FirstAsync();
            var futuro = await seed.AssegnazioniTeam.Include(a => a.Persone)
                .Where(a => a.TeamId == team.Id && a.Data > passato.Data && a.Persone.Any())
                .OrderBy(a => a.Data).ThenBy(a => a.Slot)
                .FirstAsync();
            var istante = RichiesteTempo.InizioSlot(passato.Data, passato.Slot).AddMinutes(1);

            var store = new TeamUndoStore(() => istante);
            var supervisore = Guid.NewGuid();
            var elimina = new EliminaTeamCommand { TeamId = team.Id, Istante = istante };
            string token = null;
            await new TeamService(seed).Handle(elimina,
                s => Assert.True(store.ProvaRegistra(supervisore, s, out token)));

            Assert.DoesNotContain(elimina.Ripristino.Assegnazioni, a => a.Id == passato.Id);
            Assert.Contains(elimina.Ripristino.Assegnazioni, a => a.Id == futuro.Id);

            // Undo valido: riattiva il team, ripristina il profilo capogruppo e non duplica il turno passato.
            await using (var dbUndo = ContestoDiTest.Apri(options))
            {
                TeamUndoLease lease = null;
                var applicato = await new TeamService(dbUndo).AnnullaConToken(
                    () => store.ProvaAcquisisci(token, supervisore, out lease) ? lease.Snapshot : null,
                    () => store.Completa(lease));
                Assert.True(applicato);
                // Token monouso: un secondo tentativo con lo stesso token è rifiutato.
                Assert.False(store.ProvaAcquisisci(token, supervisore, out _));
            }

            await using (var lettura = ContestoDiTest.Apri(options))
            {
                Assert.Null((await lettura.Team.SingleAsync(t => t.Id == team.Id)).DataArchiviazione);
                Assert.Single(await lettura.AssegnazioniTeam.Where(a => a.Id == passato.Id).ToListAsync());
                Assert.Single(await lettura.AssegnazioniTeam.Where(a => a.Id == futuro.Id).ToListAsync());
                var login = await ServiziDiTest.Shared(lettura).Query(new CheckLoginCredentialsQuery
                    { Email = capogruppoEmail, Password = DataGenerator.PasswordDiProva });
                Assert.Equal(Profilo.Capogruppo, login.Profilo);
            }

            // Seconda archiviazione + mutazione ABA su uno slot futuro (assegnato e rimosso): l'Undo successivo rifiuta.
            string secondoToken = null;
            await using (var dbElimina2 = ContestoDiTest.Apri(options))
                await new TeamService(dbElimina2).Handle(new EliminaTeamCommand { TeamId = team.Id, Istante = istante },
                    s => Assert.True(store.ProvaRegistra(supervisore, s, out secondoToken)));

            await using (var dbPiano = ContestoDiTest.Apri(options))
            {
                var piano = Pianificazione(dbPiano);
                await piano.Handle(new AssegnaTeamCommand
                    { BarcaId = futuro.BarcaId, Data = futuro.Data, Slot = futuro.Slot, Oggi = Oggi, TeamId = altroTeamId });
                await piano.Handle(new RimuoviTeamCommand
                    { BarcaId = futuro.BarcaId, Data = futuro.Data, Slot = futuro.Slot, Oggi = Oggi, TeamAttualeId = altroTeamId });
            }

            await using (var dbUndo2 = ContestoDiTest.Apri(options))
            {
                TeamUndoLease lease = null;
                await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => new TeamService(dbUndo2).AnnullaConToken(
                    () => store.ProvaAcquisisci(secondoToken, supervisore, out lease) ? lease.Snapshot : null,
                    () => store.Completa(lease)));
            }
        }
    }
}
