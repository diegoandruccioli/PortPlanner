using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Notifiche;

namespace PortPlanner.Tests
{
    public partial class RichiesteTests
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);
        private static readonly DateOnly DataRichiesta = Oggi.AddDays(3);
        private static readonly Slot SlotRichiesto = Slot.Dalle12Alle18;
        private static readonly DateTimeOffset InizioSlot = RichiesteTempo.InizioSlot(DataRichiesta, SlotRichiesto);
        private static readonly DateTimeOffset PrimaDelloSlot = InizioSlot.AddMinutes(-1);
        private static readonly DateTimeOffset PrimaDellOggi = new(2026, 11, 16, 0, 0, 0, TimeSpan.Zero);

        private sealed class Ambiente : IDisposable
        {
            public PortPlannerDbContext Db { get; }
            public Utente Supervisore { get; }
            public Utente Richiedente { get; }
            public Utente Destinatario { get; }
            public Utente AltroCapogruppo { get; }
            public Dipendente Persona { get; }
            public Dipendente PersonaSenzaTeam { get; }
            public Team TeamRichiedente { get; }
            public Team TeamDestinatario { get; }
            public Team AltroTeamRichiedente { get; }
            public Barca Barca { get; }

            public Ambiente()
            {
                var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                    .UseInMemoryDatabase(Guid.NewGuid().ToString())
                    .Options;
                Db = new PortPlannerDbContext(options);

                Supervisore = new Utente
                {
                    Id = Guid.NewGuid(),
                    Email = "supervisore@portplanner.it",
                    PasswordHash = Utente.CalcolaHash("x"),
                    Nome = "Mario",
                    Cognome = "Rossi",
                    IsSupervisore = true
                };
                Richiedente = NuovoUtente("Anna", "Conti");
                Destinatario = NuovoUtente("Marco", "Bruno");
                AltroCapogruppo = NuovoUtente("Paolo", "Riva");

                var dipRichiedente = NuovoDipendente(Richiedente);
                Persona = NuovoDipendente(Destinatario);
                var dipAltroCapogruppo = NuovoDipendente(AltroCapogruppo);
                PersonaSenzaTeam = NuovoDipendente(NuovoUtente("Marta", "Pini"));

                TeamRichiedente = NuovoTeam("Team richiedente", dipRichiedente);
                TeamDestinatario = NuovoTeam("Team destinatario", Persona);
                AltroTeamRichiedente = NuovoTeam("Altro team", dipAltroCapogruppo);
                AssegnaAlTeam(dipRichiedente, TeamRichiedente);
                AssegnaAlTeam(Persona, TeamDestinatario);
                AssegnaAlTeam(dipAltroCapogruppo, AltroTeamRichiedente);

                var sito = new Sito { Id = Guid.NewGuid(), Nome = "Sito 1", Ordine = 1 };
                Barca = new Barca
                {
                    Id = Guid.NewGuid(),
                    Nome = "Barca A",
                    Sito = sito,
                    Arrivo = Oggi,
                    Partenza = Oggi.AddDays(10),
                    TipoMerce = TipoMerce.Container,
                    QuantitaMerce = 100
                };
                Barca.AssegnazioniTeam.Add(NuovaAssegnazione(TeamRichiedente, DataRichiesta));
                Barca.AssegnazioniTeam.Add(NuovaAssegnazione(AltroTeamRichiedente, DataRichiesta));
                Barca.AssegnazioniTeam.Add(NuovaAssegnazione(TeamRichiedente, DataRichiesta.AddDays(1)));
                Barca.AssegnazioniTeam.Add(NuovaAssegnazione(AltroTeamRichiedente, DataRichiesta.AddDays(1)));

                Db.Utenti.AddRange(Supervisore, Richiedente, Destinatario, AltroCapogruppo, PersonaSenzaTeam.Utente);
                Db.Team.AddRange(TeamRichiedente, TeamDestinatario, AltroTeamRichiedente);
                Db.Dipendenti.AddRange(dipRichiedente, Persona, dipAltroCapogruppo, PersonaSenzaTeam);
                Db.Barche.Add(Barca);
                Db.SaveChanges();
            }

            public void Dispose() => Db.Dispose();
        }

        private static Utente NuovoUtente(string nome, string cognome) => new()
        {
            Id = Guid.NewGuid(),
            Email = $"{nome}.{cognome}@portplanner.it".ToLowerInvariant(),
            PasswordHash = Utente.CalcolaHash("x"),
            Nome = nome,
            Cognome = cognome
        };

        private static Dipendente NuovoDipendente(Utente utente)
        {
            var dipendente = new Dipendente
            {
                Id = Guid.NewGuid(),
                Utente = utente,
                UtenteId = utente.Id,
                TipoContratto = TipoContratto.AContratto,
                OreSettimanali = 36,
                DataInizioContratto = new DateOnly(2020, 1, 1),
                RuoloPrincipale = Ruolo.Operaio
            };
            utente.Dipendente = dipendente;
            return dipendente;
        }

        private static Team NuovoTeam(string nome, Dipendente capogruppo) => new()
        {
            Id = Guid.NewGuid(),
            Nome = nome,
            Capogruppo = capogruppo,
            CapogruppoId = capogruppo.Id,
            Membri = { capogruppo }
        };

        private static void AssegnaAlTeam(Dipendente dipendente, Team team)
        {
            dipendente.Team = team;
            dipendente.TeamId = team.Id;
        }

        private static AssegnazioneTeam NuovaAssegnazione(Team team, DateOnly data) => new()
        {
            Id = Guid.NewGuid(),
            BarcaId = Guid.Empty,
            Data = data,
            Slot = SlotRichiesto,
            Team = team,
            TeamId = team.Id,
            Origine = OrigineAssegnazione.Supervisore
        };

        private static async Task AggiungiTurnoConfermato(Ambiente ambiente, Slot slot)
        {
            var assegnazioneTeam = new AssegnazioneTeam
            {
                Id = Guid.NewGuid(),
                Barca = ambiente.Barca,
                BarcaId = ambiente.Barca.Id,
                Data = DataRichiesta,
                Slot = slot,
                Team = ambiente.TeamDestinatario,
                TeamId = ambiente.TeamDestinatario.Id,
                Origine = OrigineAssegnazione.Supervisore
            };
            ambiente.Db.AssegnazioniTeam.Add(assegnazioneTeam);
            ambiente.Db.AssegnazioniPersone.Add(new AssegnazionePersona
            {
                Id = Guid.NewGuid(),
                AssegnazioneTeam = assegnazioneTeam,
                AssegnazioneTeamId = assegnazioneTeam.Id,
                Dipendente = ambiente.Persona,
                DipendenteId = ambiente.Persona.Id,
                Ruolo = Ruolo.Operaio
            });
            await ambiente.Db.SaveChangesAsync();
        }

        private static async Task<Barca> AggiungiAltraBarcaConTeamRichiedente(Ambiente ambiente)
        {
            var barca = new Barca
            {
                Id = Guid.NewGuid(),
                Nome = "Barca B",
                Sito = ambiente.Barca.Sito,
                SitoId = ambiente.Barca.SitoId,
                Arrivo = Oggi,
                Partenza = Oggi.AddDays(10),
                TipoMerce = TipoMerce.Container,
                QuantitaMerce = 100
            };
            barca.AssegnazioniTeam.Add(new AssegnazioneTeam
            {
                Id = Guid.NewGuid(),
                Barca = barca,
                BarcaId = barca.Id,
                Data = DataRichiesta,
                Slot = SlotRichiesto,
                Team = ambiente.TeamRichiedente,
                TeamId = ambiente.TeamRichiedente.Id,
                Origine = OrigineAssegnazione.Supervisore
            });
            ambiente.Db.Barche.Add(barca);
            await ambiente.Db.SaveChangesAsync();
            return barca;
        }

        private static async Task<AssegnazionePersona> AggiungiPersonaAlTeamRichiedente(Ambiente ambiente, Dipendente persona)
        {
            var assegnazioneTeam = ambiente.Barca.AssegnazioniTeam.Single(a =>
                a.TeamId == ambiente.TeamRichiedente.Id
                && a.Data == DataRichiesta
                && a.Slot == SlotRichiesto);
            var assegnazionePersona = new AssegnazionePersona
            {
                Id = Guid.NewGuid(),
                AssegnazioneTeam = assegnazioneTeam,
                AssegnazioneTeamId = assegnazioneTeam.Id,
                Dipendente = persona,
                DipendenteId = persona.Id,
                Ruolo = Ruolo.Operaio
            };
            ambiente.Db.AssegnazioniPersone.Add(assegnazionePersona);
            await ambiente.Db.SaveChangesAsync();
            return assegnazionePersona;
        }

        private static CreaRichiestaCommand NuovoComando(Ambiente ambiente, Guid? dipendenteId = null,
            Guid? teamRichiedenteId = null, Guid? richiedenteId = null) => new()
        {
            DipendenteId = dipendenteId ?? ambiente.Persona.Id,
            BarcaId = ambiente.Barca.Id,
            Data = DataRichiesta,
            Slot = SlotRichiesto,
            Ruolo = Ruolo.Operaio,
            TeamRichiedenteId = teamRichiedenteId ?? ambiente.TeamRichiedente.Id,
            RichiedenteId = richiedenteId ?? ambiente.Richiedente.Id,
            Istante = PrimaDelloSlot
        };

        [Theory]
        [InlineData("DipendenteId", "Il dipendente non esiste più.")]
        [InlineData("RichiedenteId", "Il richiedente non esiste più.")]
        [InlineData("BarcaId", "La barca non esiste più.")]
        public async Task Crea_richiesta_con_identificativo_inesistente_restituisce_un_errore_di_dominio(
            string campo, string messaggio)
        {
            using var ambiente = new Ambiente();
            var comando = NuovoComando(ambiente);
            switch (campo)
            {
                case "DipendenteId": comando.DipendenteId = Guid.NewGuid(); break;
                case "RichiedenteId": comando.RichiedenteId = Guid.NewGuid(); break;
                case "BarcaId": comando.BarcaId = Guid.NewGuid(); break;
            }

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Crea(ambiente, comando));

            Assert.Equal(messaggio, errore.Message);
            Assert.False(await ambiente.Db.Richieste.AnyAsync());
        }

        [Fact]
        public async Task Ritira_richiesta_inesistente_restituisce_un_errore_di_dominio()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            var servizio = ServiziDiTest.Richieste(ambiente.Db);

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(
                new RitiraRichiestaCommand
                {
                    RichiestaId = Guid.NewGuid(), RichiedenteId = richiesta.RichiedenteId, Istante = PrimaDelloSlot
                }));

            Assert.Equal("La richiesta non esiste più.", errore.Message);
            Assert.Equal(StatoRichiesta.InAttesa, (await ambiente.Db.Richieste.AsNoTracking().SingleAsync()).Stato);
        }

        private static async Task<RichiestaDTO> Crea(Ambiente ambiente, CreaRichiestaCommand comando = null) =>
            await ServiziDiTest.Richieste(ambiente.Db).Handle(comando ?? NuovoComando(ambiente));

        private static async Task AssertCreazioneNonValida(Ambiente ambiente, CreaRichiestaCommand comando, string messaggio)
        {
            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Crea(ambiente, comando));

            Assert.Equal(messaggio, errore.Message);
            Assert.Empty(ambiente.Db.Richieste);
        }

        private static Task<RichiestaDTO> Accetta(Ambiente ambiente, Guid id, Guid? decisoreId = null,
            DateTimeOffset? istante = null) =>
            ServiziDiTest.Richieste(ambiente.Db).Handle(new AccettaRichiestaCommand
            {
                RichiestaId = id,
                DecisoreId = decisoreId ?? ambiente.Destinatario.Id,
                Istante = istante ?? PrimaDelloSlot
            });

        [Fact]
        public async Task Creazione_imposta_destinatario_capogruppo_e_stato_in_attesa()
        {
            using var ambiente = new Ambiente();

            var richiesta = await Crea(ambiente);

            Assert.Equal(ambiente.Destinatario.Id, richiesta.DestinatarioId);
            Assert.Equal(ambiente.Richiedente.Id, richiesta.RichiedenteId);
            Assert.Equal(StatoRichiesta.InAttesa, richiesta.Stato);
            Assert.Empty(richiesta.Avvisi);
        }

        [Fact]
        public async Task Creazione_rifiutata_se_lo_slot_e_gia_iniziato()
        {
            using var ambiente = new Ambiente();
            var comando = NuovoComando(ambiente);
            comando.Istante = InizioSlot;

            await AssertCreazioneNonValida(
                ambiente,
                comando,
                "Non è possibile creare una richiesta per uno slot già iniziato.");
        }

        [Fact]
        public async Task Creazione_rifiutata_se_il_richiedente_non_e_autorizzato()
        {
            using var ambiente = new Ambiente();
            var comando = NuovoComando(ambiente, richiedenteId: ambiente.AltroCapogruppo.Id);

            await AssertCreazioneNonValida(
                ambiente,
                comando,
                "Solo il capogruppo del team o il supervisore può creare la richiesta.");
        }

        [Fact]
        public async Task Creazione_rifiutata_se_la_persona_appartiene_al_team_richiedente()
        {
            using var ambiente = new Ambiente();
            var comando = NuovoComando(ambiente, dipendenteId: ambiente.TeamRichiedente.CapogruppoId);

            await AssertCreazioneNonValida(
                ambiente,
                comando,
                "Una persona del team richiedente non va richiesta da un altro team.");
        }

        [Fact]
        public async Task Creazione_rifiutata_se_la_data_e_fuori_dal_periodo_della_barca()
        {
            using var ambiente = new Ambiente();
            var comando = NuovoComando(ambiente);
            comando.Data = ambiente.Barca.Partenza.AddDays(1);

            await AssertCreazioneNonValida(
                ambiente,
                comando,
                "La data richiesta non rientra nel periodo della barca.");
        }

        [Fact]
        public async Task Creazione_rifiutata_se_il_ruolo_non_e_abilitato()
        {
            using var ambiente = new Ambiente();
            var comando = NuovoComando(ambiente);
            comando.Ruolo = Ruolo.Gruista;

            await AssertCreazioneNonValida(
                ambiente,
                comando,
                "La persona non è abilitata al ruolo richiesto.");
        }

        [Fact]
        public async Task Creazione_rifiutata_se_il_team_non_e_assegnato_allo_slot()
        {
            using var ambiente = new Ambiente();
            var comando = NuovoComando(ambiente);
            comando.Data = DataRichiesta.AddDays(2);

            await AssertCreazioneNonValida(
                ambiente,
                comando,
                "Il team richiedente non è assegnato allo slot richiesto.");
        }

        [Fact]
        public void Inizio_slot_rispetta_ora_legale_e_solare_di_Europe_Rome()
        {
            var casi = new[]
            {
                (new DateOnly(2026, 3, 29), Slot.Dalle0Alle6, new DateTimeOffset(2026, 3, 28, 23, 0, 0, TimeSpan.Zero)),
                (new DateOnly(2026, 3, 29), Slot.Dalle6Alle12, new DateTimeOffset(2026, 3, 29, 4, 0, 0, TimeSpan.Zero)),
                (new DateOnly(2026, 10, 25), Slot.Dalle0Alle6, new DateTimeOffset(2026, 10, 24, 22, 0, 0, TimeSpan.Zero)),
                (new DateOnly(2026, 10, 25), Slot.Dalle18Alle24, new DateTimeOffset(2026, 10, 25, 17, 0, 0, TimeSpan.Zero))
            };

            foreach (var (data, slot, atteso) in casi)
                Assert.Equal(atteso, RichiesteTempo.InizioSlot(data, slot));
        }

        [Fact]
        public async Task Una_richiesta_a_una_persona_senza_team_va_al_supervisore()
        {
            using var ambiente = new Ambiente();

            var richiesta = await Crea(ambiente, NuovoComando(ambiente, ambiente.PersonaSenzaTeam.Id));

            Assert.Equal(ambiente.Supervisore.Id, richiesta.DestinatarioId);
            var accettata = await Accetta(ambiente, richiesta.Id, ambiente.Supervisore.Id);
            Assert.Equal(TipoNotifica.AggiuntaAdAltroTeamPerSlot, Assert.Single(ambiente.Db.Notifiche).Tipo);
            Assert.Equal(ambiente.Supervisore.Id, accettata.DecisoreId);
        }

        [Fact]
        public async Task Il_supervisore_puo_essere_richiedente_senza_diventare_destinatario()
        {
            using var ambiente = new Ambiente();

            var richiesta = await Crea(ambiente, NuovoComando(ambiente, richiedenteId: ambiente.Supervisore.Id));

            Assert.Equal(ambiente.Supervisore.Id, richiesta.RichiedenteId);
            Assert.Equal(ambiente.Destinatario.Id, richiesta.DestinatarioId);
            Assert.Equal(StatoRichiesta.InAttesa, richiesta.Stato);
        }

        [Fact]
        public async Task Il_supervisore_decide_al_posto_del_destinatario_e_registra_entrambi()
        {
            using var ambiente = new Ambiente();
            var creazione = NuovoComando(ambiente);
            creazione.Istante = PrimaDelloSlot.AddDays(-2);
            var richiesta = await Crea(ambiente, creazione);

            var accettata = await Accetta(ambiente, richiesta.Id, ambiente.Supervisore.Id);

            Assert.Equal(StatoRichiesta.Accettata, accettata.Stato);
            Assert.Equal(ambiente.Destinatario.Id, accettata.DestinatarioId);
            Assert.Equal(ambiente.Supervisore.Id, accettata.DecisoreId);
            Assert.Equal(PrimaDelloSlot, accettata.DecisaIl);
            var assegnazione = Assert.Single(ambiente.Db.AssegnazioniPersone);
            Assert.Equal(PrimaDelloSlot, assegnazione.AssegnatoIl);
            Assert.NotEqual(creazione.Istante, assegnazione.AssegnatoIl);
            var notifica = Assert.Single(ambiente.Db.Notifiche);
            Assert.Equal(TipoNotifica.AggiuntaAdAltroTeamPerSlot, notifica.Tipo);
            Assert.Equal(assegnazione.DipendenteId, notifica.DipendenteId);
            Assert.Equal(assegnazione.AssegnatoIl, notifica.Data);
            Assert.Equal(richiesta.BarcaId, notifica.BarcaTurnoId);
            Assert.Equal(DataRichiesta, notifica.GiornoTurno);
            Assert.Equal(SlotRichiesto, notifica.SlotTurno);
            Assert.EndsWith("Preavviso breve", notifica.Dettaglio);
            Assert.Equal(notifica.Id, Assert.Single(accettata.NotifichePerDipendente[notifica.DipendenteId]));
            Assert.Equal(ambiente.Persona.Id, assegnazione.DipendenteId);
            Assert.Equal(Ruolo.Operaio, assegnazione.Ruolo);
            Assert.Equal(ambiente.TeamRichiedente.Id, assegnazione.AssegnazioneTeam.TeamId);
        }

        [Fact]
        public async Task Il_destinatario_puo_accettare_e_la_persona_entra_nello_slot()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);

            var accettata = await Accetta(ambiente, richiesta.Id);

            Assert.Equal(StatoRichiesta.Accettata, accettata.Stato);
            Assert.Equal(ambiente.Destinatario.Id, accettata.DecisoreId);
            Assert.Single(ambiente.Db.AssegnazioniPersone);
        }

        [Fact]
        public async Task Il_capogruppo_di_un_altro_team_non_puo_decidere()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                Accetta(ambiente, richiesta.Id, ambiente.AltroCapogruppo.Id));

            Assert.Equal(StatoRichiesta.InAttesa, ambiente.Db.Richieste.Single().Stato);
            Assert.Empty(ambiente.Db.AssegnazioniPersone);
        }

        [Fact]
        public async Task Un_rifiuto_registra_decisore_e_istante_senza_assegnare_la_persona()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);

            var rifiutata = await ServiziDiTest.Richieste(ambiente.Db).Handle(new RifiutaRichiestaCommand
            {
                RichiestaId = richiesta.Id,
                DecisoreId = ambiente.Destinatario.Id,
                Istante = PrimaDelloSlot
            });

            Assert.Equal(StatoRichiesta.Rifiutata, rifiutata.Stato);
            Assert.Equal(ambiente.Destinatario.Id, rifiutata.DecisoreId);
            Assert.Equal(PrimaDelloSlot, rifiutata.DecisaIl);
            Assert.Empty(ambiente.Db.AssegnazioniPersone);
        }

        [Fact]
        public async Task Richieste_concorrenti_per_lo_stesso_slot_sono_salvate_con_avviso()
        {
            using var ambiente = new Ambiente();
            await Crea(ambiente);

            var richiesta = await Crea(ambiente, NuovoComando(
                ambiente,
                teamRichiedenteId: ambiente.AltroTeamRichiedente.Id,
                richiedenteId: ambiente.AltroCapogruppo.Id));

            Assert.Equal(StatoRichiesta.InAttesa, richiesta.Stato);
            Assert.Single(richiesta.Avvisi);
            Assert.Equal(2, ambiente.Db.Richieste.Count());
        }

        [Fact]
        public async Task Non_si_puo_creare_una_richiesta_duplicata_dello_stesso_team_su_un_altra_barca()
        {
            using var ambiente = new Ambiente();
            await Crea(ambiente);
            var altraBarca = await AggiungiAltraBarcaConTeamRichiedente(ambiente);
            var comando = NuovoComando(ambiente);
            comando.BarcaId = altraBarca.Id;

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Crea(ambiente, comando));

            Assert.Contains("Esiste già una richiesta in attesa", errore.Message);
            Assert.Single(ambiente.Db.Richieste);
        }

        [Fact]
        public async Task Creazione_rifiutata_se_la_persona_e_gia_assegnata_nello_slot()
        {
            using var ambiente = new Ambiente();
            await AggiungiTurnoConfermato(ambiente, SlotRichiesto);

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Crea(ambiente));

            Assert.Contains("La persona è già assegnata", errore.Message);
            Assert.Empty(ambiente.Db.Richieste);
        }

        [Fact]
        public async Task Accettazione_rifiutata_se_persona_gia_assegnata()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            await AggiungiTurnoConfermato(ambiente, SlotRichiesto);

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                Accetta(ambiente, richiesta.Id));

            Assert.Contains("La persona è già assegnata", errore.Message);
            Assert.Equal(StatoRichiesta.InAttesa, ambiente.Db.Richieste.Single().Stato);
            Assert.Single(ambiente.Db.AssegnazioniPersone);
        }

        [Fact]
        public async Task Valuta_turno_restituisce_separatamente_gli_avvisi_dipendenti_dalle_richieste()
        {
            using var ambiente = new Ambiente();
            await Crea(ambiente);
            await AggiungiTurnoConfermato(ambiente, Slot.Dalle6Alle12);

            var esito = await ValidazioneService.ValutaTurno(ambiente.Db, new ValutaTurnoQuery
            {
                DipendenteId = ambiente.Persona.Id,
                Data = DataRichiesta,
                Slot = Slot.Dalle18Alle24,
                Istante = PrimaDelloSlot
            });

            Assert.Equal(new[] { TipoAvviso.RiposoGiornaliero, TipoAvviso.PreavvisoBreve }, esito.Avvisi.Select(a => a.Tipo));
            Assert.Contains(esito.AvvisiConRichieste, avviso => avviso.Tipo == TipoAvviso.TurniConsecutivi);
            Assert.NotEmpty(esito.AvvisiConRichieste);
            Assert.All(esito.AvvisiConRichieste, avviso =>
                Assert.StartsWith("Se accetti la richiesta in attesa: ", avviso.Testo));
        }

        [Fact]
        public async Task La_richiesta_nello_slot_valutato_non_viene_contata_due_volte()
        {
            using var ambiente = new Ambiente();
            await Crea(ambiente);
            await AggiungiTurnoConfermato(ambiente, Slot.Dalle6Alle12);

            var esito = await ValidazioneService.ValutaTurno(ambiente.Db, new ValutaTurnoQuery
            {
                DipendenteId = ambiente.Persona.Id,
                Data = DataRichiesta,
                Slot = SlotRichiesto,
                Istante = PrimaDelloSlot
            });

            Assert.Equal(new[] { TipoAvviso.TurniConsecutivi, TipoAvviso.PreavvisoBreve }, esito.Avvisi.Select(a => a.Tipo));
            Assert.Empty(esito.AvvisiConRichieste);
        }

        [Fact]
        public async Task Il_richiedente_puo_ritirare_solo_una_richiesta_in_attesa()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);

            var ritirata = await ServiziDiTest.Richieste(ambiente.Db).Handle(new RitiraRichiestaCommand
            {
                RichiestaId = richiesta.Id,
                RichiedenteId = ambiente.Richiedente.Id,
                Istante = PrimaDelloSlot
            });

            Assert.Equal(StatoRichiesta.Ritirata, ritirata.Stato);
            Assert.Null(ritirata.DecisoreId);
            Assert.Null(ritirata.DecisaIl);
        }

        [Fact]
        public async Task Il_richiedente_non_puo_ritirare_una_richiesta_accettata()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            await Accetta(ambiente, richiesta.Id);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Richieste(ambiente.Db).Handle(new RitiraRichiestaCommand
                {
                    RichiestaId = richiesta.Id,
                    RichiedenteId = ambiente.Richiedente.Id,
                    Istante = PrimaDelloSlot
                }));
            Assert.Equal(StatoRichiesta.Accettata, ambiente.Db.Richieste.Single().Stato);
        }

        [Fact]
        public async Task Il_richiedente_non_puo_ritirare_una_richiesta_rifiutata()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            await ServiziDiTest.Richieste(ambiente.Db).Handle(new RifiutaRichiestaCommand
            {
                RichiestaId = richiesta.Id,
                DecisoreId = ambiente.Destinatario.Id,
                Istante = PrimaDelloSlot
            });

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Richieste(ambiente.Db).Handle(new RitiraRichiestaCommand
                {
                    RichiestaId = richiesta.Id,
                    RichiedenteId = ambiente.Richiedente.Id,
                    Istante = PrimaDelloSlot
                }));
            Assert.Equal(StatoRichiesta.Rifiutata, ambiente.Db.Richieste.Single().Stato);
        }

        [Fact]
        public async Task Un_altro_utente_non_puo_ritirare_la_richiesta()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Richieste(ambiente.Db).Handle(new RitiraRichiestaCommand
                {
                    RichiestaId = richiesta.Id,
                    RichiedenteId = ambiente.Supervisore.Id,
                    Istante = PrimaDelloSlot
                }));
            Assert.Equal(StatoRichiesta.InAttesa, ambiente.Db.Richieste.Single().Stato);
        }

        [Fact]
        public async Task Non_si_puo_rifiutare_o_ritirare_dopo_l_inizio_dello_slot()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            var servizio = ServiziDiTest.Richieste(ambiente.Db);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizio.Handle(new RifiutaRichiestaCommand
                {
                    RichiestaId = richiesta.Id,
                    DecisoreId = ambiente.Destinatario.Id,
                    Istante = InizioSlot
                }));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizio.Handle(new RitiraRichiestaCommand
                {
                    RichiestaId = richiesta.Id,
                    RichiedenteId = ambiente.Richiedente.Id,
                    Istante = InizioSlot
                }));
            Assert.Equal(StatoRichiesta.InAttesa, ambiente.Db.Richieste.Single().Stato);
        }

        [Fact]
        public async Task Annullare_un_accettazione_letta_corregge_solo_la_sua_notifica()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            var prima = await Accetta(ambiente, richiesta.Id);
            var originale = Assert.Single(ambiente.Db.Notifiche);
            originale.Letto = true;
            await ambiente.Db.SaveChangesAsync();

            var annullata = await ServiziDiTest.Richieste(ambiente.Db).Handle(new AnnullaAccettazioneCommand
            {
                RichiestaId = richiesta.Id, DecisioneId = prima.DecisioneId,
                DecisoreId = ambiente.Supervisore.Id, Istante = PrimaDelloSlot.AddSeconds(1)
            });

            Assert.True(ambiente.Db.Notifiche.Single(n => n.Id == originale.Id).Letto);
            var correzione = Assert.Single(ambiente.Db.Notifiche.Where(n => n.Tipo == TipoNotifica.TurnoRimosso));
            Assert.Contains(correzione.Id, annullata.NotifichePerDipendente[originale.DipendenteId]);
        }

        [Fact]
        public async Task Annullare_un_accoglimento_rimuove_l_assegnazione_e_azzera_la_decisione()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            var prima = await Accetta(ambiente, richiesta.Id);
            Assert.Equal(prima.AssegnazionePersonaId, prima.AssegnazionePersonaIdStorico);
            Assert.Equal(richiesta.DipendenteId, prima.AssegnazioneDipendenteIdStorico);

            var annullata = await ServiziDiTest.Richieste(ambiente.Db).Handle(new AnnullaAccettazioneCommand
            {
                RichiestaId = richiesta.Id,
                DecisoreId = ambiente.Supervisore.Id,
                Istante = PrimaDelloSlot
            });

            Assert.Equal(StatoRichiesta.InAttesa, annullata.Stato);
            Assert.Null(annullata.DecisoreId);
            Assert.Null(annullata.DecisaIl);
            Assert.Null(annullata.AssegnazionePersonaId);
            Assert.Empty(ambiente.Db.AssegnazioniPersone);
            Assert.Equal(prima.AssegnazionePersonaId, annullata.AssegnazionePersonaIdStorico);
            Assert.Equal(richiesta.DipendenteId, annullata.AssegnazioneDipendenteIdStorico);
            Assert.Empty(ambiente.Db.Notifiche);
            Assert.Equal(prima.NotifichePerDipendente[richiesta.DipendenteId], annullata.NotifichePerDipendente[richiesta.DipendenteId]);
            var nuovoIstante = PrimaDelloSlot.AddSeconds(30);
            var seconda = await Accetta(ambiente, richiesta.Id, istante: nuovoIstante);
            Assert.Equal(nuovoIstante, Assert.Single(ambiente.Db.AssegnazioniPersone).AssegnatoIl);
            Assert.Equal(nuovoIstante, Assert.Single(ambiente.Db.Notifiche).Data);
            Assert.NotEqual(prima.AssegnazionePersonaId, seconda.AssegnazionePersonaId);
            Assert.Equal(prima.AssegnazionePersonaId, seconda.AssegnazionePersonaIdStorico);
        }

        [Fact]
        public async Task Annulla_slot_annulla_le_pendenti_e_scollega_le_accettate_senza_cambiarne_lo_stato()
        {
            using var ambiente = new Ambiente();
            var pendente = await Crea(ambiente);
            var accettata = await Crea(ambiente, NuovoComando(ambiente, ambiente.PersonaSenzaTeam.Id));
            await Accetta(ambiente, accettata.Id, ambiente.Supervisore.Id);

            var ids = await Richiesta.AnnullaPerSlot(ambiente.Db, new AnnullaRichiesteSlotCommand
            {
                BarcaId = ambiente.Barca.Id,
                Data = DataRichiesta,
                Slot = SlotRichiesto,
                TeamRichiedenteId = ambiente.TeamRichiedente.Id
            }, salva: true);

            Assert.Contains(pendente.Id, ids);
            Assert.Contains(accettata.Id, ids);
            Assert.Equal(StatoRichiesta.Annullata, ambiente.Db.Richieste.Single(r => r.Id == pendente.Id).Stato);
            var richiestaAccettata = ambiente.Db.Richieste.Single(r => r.Id == accettata.Id);
            Assert.Equal(StatoRichiesta.Accettata, richiestaAccettata.Stato);
            Assert.Null(richiestaAccettata.AssegnazionePersona);
            Assert.Null(richiestaAccettata.AssegnazionePersonaId);

            var ore = await ServiziDiTest.Validazione(ambiente.Db).Query(new RiepilogoOreQuery
            {
                DipendenteId = ambiente.Persona.Id,
                Data = Oggi,
                Istante = PrimaDellOggi
            });
            Assert.Equal(0, ore.OreSettimanaConRichieste);
        }

        [Fact]
        public async Task Togliendo_una_persona_cambia_solo_la_sua_richiesta()
        {
            using var ambiente = new Ambiente();
            var pendente = await Crea(ambiente);
            var accettata = await Crea(ambiente, NuovoComando(ambiente, ambiente.PersonaSenzaTeam.Id));
            await Accetta(ambiente, accettata.Id, ambiente.Supervisore.Id);
            var assegnazioneAccettata = ambiente.Db.AssegnazioniPersone.Single();

            var ids = await Richiesta.AnnullaPerSlot(ambiente.Db, new AnnullaRichiesteSlotCommand
            {
                BarcaId = ambiente.Barca.Id,
                Data = DataRichiesta,
                Slot = SlotRichiesto,
                TeamRichiedenteId = ambiente.TeamRichiedente.Id,
                DipendenteId = ambiente.Persona.Id
            }, salva: true);

            Assert.Equal(new[] { pendente.Id }, ids);
            Assert.Equal(StatoRichiesta.Annullata, ambiente.Db.Richieste.Single(r => r.Id == pendente.Id).Stato);
            var richiestaAccettata = ambiente.Db.Richieste.Single(r => r.Id == accettata.Id);
            Assert.Equal(StatoRichiesta.Accettata, richiestaAccettata.Stato);
            Assert.Equal(assegnazioneAccettata.Id, richiestaAccettata.AssegnazionePersonaId);
            Assert.Same(assegnazioneAccettata, richiestaAccettata.AssegnazionePersona);
        }

        [Fact]
        public async Task Dopo_il_ripristino_la_sua_accettazione_si_puo_ancora_annullare()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente, NuovoComando(ambiente, ambiente.PersonaSenzaTeam.Id));
            var accettata = await Accetta(ambiente, richiesta.Id, ambiente.Supervisore.Id);
            var servizio = ServiziDiTest.Richieste(ambiente.Db);
            var ids = await Richiesta.AnnullaPerSlot(ambiente.Db, new AnnullaRichiesteSlotCommand
            {
                BarcaId = ambiente.Barca.Id,
                Data = DataRichiesta,
                Slot = SlotRichiesto,
                TeamRichiedenteId = ambiente.TeamRichiedente.Id,
                DipendenteId = ambiente.PersonaSenzaTeam.Id
            }, salva: true);
            ambiente.Db.AssegnazioniPersone.Remove(ambiente.Db.AssegnazioniPersone.Single());
            await ambiente.Db.SaveChangesAsync();
            var nuovaAssegnazione = await AggiungiPersonaAlTeamRichiedente(ambiente, ambiente.PersonaSenzaTeam);

            var ripristinate = await Richiesta.RipristinaPerSlot(ambiente.Db, new RipristinaRichiesteSlotCommand
            {
                RichiestaIds = ids,
                Istante = PrimaDelloSlot
            }, null);

            Assert.Equal(new[] { richiesta.Id }, ripristinate);
            var ricollegata = ambiente.Db.Richieste.Single();
            Assert.Equal(StatoRichiesta.Accettata, ricollegata.Stato);
            Assert.Equal(nuovaAssegnazione.Id, ricollegata.AssegnazionePersonaId);

            var annullata = await servizio.Handle(new AnnullaAccettazioneCommand
            {
                RichiestaId = richiesta.Id,
                DecisoreId = accettata.DecisoreId.Value,
                Istante = PrimaDelloSlot
            });

            Assert.Equal(StatoRichiesta.InAttesa, annullata.Stato);
            Assert.Null(annullata.AssegnazionePersonaId);
            Assert.Empty(ambiente.Db.AssegnazioniPersone);
        }

        [Fact]
        public async Task Ripristina_slot_non_collega_due_richieste_alla_stessa_assegnazione()
        {
            using var ambiente = new Ambiente();
            var ids = new List<Guid>();
            for (var i = 0; i < 2; i++)
            {
                var richiesta = await Crea(ambiente, NuovoComando(ambiente, ambiente.PersonaSenzaTeam.Id));
                await Accetta(ambiente, richiesta.Id, ambiente.Supervisore.Id);
                ids.AddRange(await Richiesta.AnnullaPerSlot(ambiente.Db, new AnnullaRichiesteSlotCommand
                {
                    BarcaId = ambiente.Barca.Id,
                    Data = DataRichiesta,
                    Slot = SlotRichiesto,
                    TeamRichiedenteId = ambiente.TeamRichiedente.Id
                }, salva: true));
                ambiente.Db.AssegnazioniPersone.Remove(ambiente.Db.AssegnazioniPersone.Single());
                await ambiente.Db.SaveChangesAsync();
            }
            await AggiungiPersonaAlTeamRichiedente(ambiente, ambiente.PersonaSenzaTeam);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Richiesta.RipristinaPerSlot(
                ambiente.Db,
                new RipristinaRichiesteSlotCommand { RichiestaIds = ids, Istante = PrimaDelloSlot },
                null));

            Assert.Equal(2, ids.Distinct().Count());
            Assert.Equal(0, await ambiente.Db.Richieste.AsNoTracking()
                .CountAsync(r => r.AssegnazionePersonaId != null));
        }

        [Fact]
        public async Task Ripristina_slot_riapre_le_annullate_solo_se_lo_slot_non_e_iniziato()
        {
            using var ambiente = new Ambiente();
            var prima = await Crea(ambiente);
            var seconda = await Crea(ambiente, NuovoComando(ambiente, ambiente.PersonaSenzaTeam.Id));
            var ids = await Richiesta.AnnullaPerSlot(ambiente.Db, new AnnullaRichiesteSlotCommand
            {
                BarcaId = ambiente.Barca.Id,
                Data = DataRichiesta,
                Slot = SlotRichiesto,
                TeamRichiedenteId = ambiente.TeamRichiedente.Id
            }, salva: true);

            var nonRipristinate = await Richiesta.RipristinaPerSlot(ambiente.Db, new RipristinaRichiesteSlotCommand
            {
                RichiestaIds = ids,
                Istante = InizioSlot
            }, null);

            Assert.Empty(nonRipristinate);
            Assert.All(ambiente.Db.Richieste, r => Assert.Equal(StatoRichiesta.Annullata, r.Stato));

            var ripristinate = await Richiesta.RipristinaPerSlot(ambiente.Db, new RipristinaRichiesteSlotCommand
            {
                RichiestaIds = ids,
                Istante = PrimaDelloSlot
            }, null);

            Assert.Equal(2, ripristinate.Count);
            Assert.Equal(StatoRichiesta.InAttesa, ambiente.Db.Richieste.Single(r => r.Id == prima.Id).Stato);
            Assert.Equal(StatoRichiesta.InAttesa, ambiente.Db.Richieste.Single(r => r.Id == seconda.Id).Stato);
        }

        [Fact]
        public async Task Ripristina_slot_ricollega_una_richiesta_accettata_quando_la_persona_rientra()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente, NuovoComando(ambiente, ambiente.PersonaSenzaTeam.Id));
            await Accetta(ambiente, richiesta.Id, ambiente.Supervisore.Id);
            var ids = await Richiesta.AnnullaPerSlot(ambiente.Db, new AnnullaRichiesteSlotCommand
            {
                BarcaId = ambiente.Barca.Id,
                Data = DataRichiesta,
                Slot = SlotRichiesto,
                TeamRichiedenteId = ambiente.TeamRichiedente.Id
            }, salva: true);
            ambiente.Db.AssegnazioniPersone.Remove(ambiente.Db.AssegnazioniPersone.Single());
            await ambiente.Db.SaveChangesAsync();

            var senzaPersonaRientrata = await Richiesta.RipristinaPerSlot(ambiente.Db, new RipristinaRichiesteSlotCommand
            {
                RichiestaIds = ids,
                Istante = PrimaDelloSlot
            }, null);
            Assert.Empty(senzaPersonaRientrata);
            Assert.Null(ambiente.Db.Richieste.Single().AssegnazionePersonaId);

            var nuovaAssegnazione = await AggiungiPersonaAlTeamRichiedente(ambiente, ambiente.PersonaSenzaTeam);
            var ripristinate = await Richiesta.RipristinaPerSlot(ambiente.Db, new RipristinaRichiesteSlotCommand
            {
                RichiestaIds = ids,
                Istante = PrimaDelloSlot
            }, null);

            Assert.Contains(richiesta.Id, ripristinate);
            var accettata = ambiente.Db.Richieste.Single();
            Assert.Equal(StatoRichiesta.Accettata, accettata.Stato);
            Assert.Equal(nuovaAssegnazione.Id, accettata.AssegnazionePersonaId);
        }

        [Fact]
        public async Task Un_altro_capogruppo_non_puo_annullare_un_accoglimento()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            await Accetta(ambiente, richiesta.Id);

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Richieste(ambiente.Db).Handle(new AnnullaAccettazioneCommand
                {
                    RichiestaId = richiesta.Id,
                    DecisoreId = ambiente.AltroCapogruppo.Id,
                    Istante = PrimaDelloSlot
                }));

            Assert.Contains("Solo chi ha preso la decisione o un supervisore", errore.Message);
            Assert.Equal(StatoRichiesta.Accettata, ambiente.Db.Richieste.Single().Stato);
            Assert.Single(ambiente.Db.AssegnazioniPersone);
        }

        [Fact]
        public async Task Non_si_puo_annullare_un_accoglimento_dopo_l_inizio_dello_slot()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            await Accetta(ambiente, richiesta.Id);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Richieste(ambiente.Db).Handle(new AnnullaAccettazioneCommand
                {
                    RichiestaId = richiesta.Id,
                    DecisoreId = ambiente.Destinatario.Id,
                    Istante = InizioSlot
                }));
            Assert.Equal(StatoRichiesta.Accettata, ambiente.Db.Richieste.Single().Stato);
            Assert.Single(ambiente.Db.AssegnazioniPersone);
        }

        [Fact]
        public async Task Non_si_puo_annullare_un_accoglimento_se_l_assegnazione_non_esiste_piu()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            await Accetta(ambiente, richiesta.Id);
            ambiente.Db.AssegnazioniPersone.Remove(ambiente.Db.AssegnazioniPersone.Single());
            await ambiente.Db.SaveChangesAsync();

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Richieste(ambiente.Db).Handle(new AnnullaAccettazioneCommand
                {
                    RichiestaId = richiesta.Id,
                    DecisoreId = ambiente.Destinatario.Id,
                    Istante = PrimaDelloSlot
                }));
            Assert.Equal(StatoRichiesta.Accettata, ambiente.Db.Richieste.Single().Stato);
        }

        [Fact]
        public async Task Non_si_puo_annullare_un_accoglimento_se_la_persona_e_stata_spostata()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            await Accetta(ambiente, richiesta.Id);
            var assegnazionePersona = ambiente.Db.AssegnazioniPersone.Single();
            assegnazionePersona.AssegnazioneTeam = ambiente.Barca.AssegnazioniTeam
                .Single(a => a.TeamId == ambiente.AltroTeamRichiedente.Id && a.Data == DataRichiesta);
            await ambiente.Db.SaveChangesAsync();

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Richieste(ambiente.Db).Handle(new AnnullaAccettazioneCommand
                {
                    RichiestaId = richiesta.Id,
                    DecisoreId = ambiente.Destinatario.Id,
                    Istante = PrimaDelloSlot
                }));
            Assert.Equal(StatoRichiesta.Accettata, ambiente.Db.Richieste.Single().Stato);
            Assert.Single(ambiente.Db.AssegnazioniPersone);
        }

        [Fact]
        public async Task Annullare_un_rifiuto_riporta_la_richiesta_in_attesa()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            await ServiziDiTest.Richieste(ambiente.Db).Handle(new RifiutaRichiestaCommand
            {
                RichiestaId = richiesta.Id,
                DecisoreId = ambiente.Destinatario.Id,
                Istante = PrimaDelloSlot
            });

            var annullata = await ServiziDiTest.Richieste(ambiente.Db).Handle(new AnnullaRifiutoCommand
            {
                RichiestaId = richiesta.Id,
                DecisoreId = ambiente.Destinatario.Id,
                Istante = PrimaDelloSlot
            });

            Assert.Equal(StatoRichiesta.InAttesa, annullata.Stato);
            Assert.Null(annullata.DecisoreId);
            Assert.Null(annullata.DecisaIl);
        }

        [Fact]
        public async Task Annullare_un_rifiuto_non_riapre_una_richiesta_duplicata_ancora_in_attesa()
        {
            using var ambiente = new Ambiente();
            var rifiutata = await Crea(ambiente);
            await ServiziDiTest.Richieste(ambiente.Db).Handle(new RifiutaRichiestaCommand
            {
                RichiestaId = rifiutata.Id,
                DecisoreId = ambiente.Destinatario.Id,
                Istante = PrimaDelloSlot
            });
            var altraBarca = await AggiungiAltraBarcaConTeamRichiedente(ambiente);
            ambiente.Db.Richieste.Add(new Richiesta
            {
                Id = Guid.NewGuid(),
                Dipendente = ambiente.Persona,
                Barca = altraBarca,
                Data = DataRichiesta,
                Slot = SlotRichiesto,
                Ruolo = Ruolo.Operaio,
                TeamRichiedente = ambiente.TeamRichiedente,
                TeamRichiedenteIdStorico = ambiente.TeamRichiedente.Id,
                TeamRichiedenteNomeStorico = ambiente.TeamRichiedente.Nome,
                Richiedente = ambiente.Richiedente,
                Destinatario = ambiente.Destinatario,
                Stato = StatoRichiesta.InAttesa
            });
            await ambiente.Db.SaveChangesAsync();

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Richieste(ambiente.Db).Handle(new AnnullaRifiutoCommand
                {
                    RichiestaId = rifiutata.Id,
                    DecisoreId = ambiente.Destinatario.Id,
                    Istante = PrimaDelloSlot
                }));

            Assert.Contains("Esiste già una richiesta in attesa", errore.Message);
            Assert.Equal(StatoRichiesta.Rifiutata, ambiente.Db.Richieste.Single(r => r.Id == rifiutata.Id).Stato);
        }

        [Fact]
        public async Task Un_altro_capogruppo_non_puo_annullare_un_rifiuto()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            await ServiziDiTest.Richieste(ambiente.Db).Handle(new RifiutaRichiestaCommand
            {
                RichiestaId = richiesta.Id,
                DecisoreId = ambiente.Destinatario.Id,
                Istante = PrimaDelloSlot
            });

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Richieste(ambiente.Db).Handle(new AnnullaRifiutoCommand
                {
                    RichiestaId = richiesta.Id,
                    DecisoreId = ambiente.AltroCapogruppo.Id,
                    Istante = PrimaDelloSlot
                }));

            Assert.Contains("Solo chi ha preso la decisione o un supervisore", errore.Message);
            Assert.Equal(StatoRichiesta.Rifiutata, ambiente.Db.Richieste.Single().Stato);
        }

        [Fact]
        public async Task Non_si_puo_annullare_un_rifiuto_dopo_l_inizio_dello_slot()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            await ServiziDiTest.Richieste(ambiente.Db).Handle(new RifiutaRichiestaCommand
            {
                RichiestaId = richiesta.Id,
                DecisoreId = ambiente.Destinatario.Id,
                Istante = PrimaDelloSlot
            });

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Richieste(ambiente.Db).Handle(new AnnullaRifiutoCommand
                {
                    RichiestaId = richiesta.Id,
                    DecisoreId = ambiente.Destinatario.Id,
                    Istante = InizioSlot
                }));
            Assert.Equal(StatoRichiesta.Rifiutata, ambiente.Db.Richieste.Single().Stato);
        }

        [Fact]
        public async Task Annullare_una_richiesta_scaduta_viene_rifiutato()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            await ServiziDiTest.Richieste(ambiente.Db).Handle(new ScadiRichiesteCommand { Istante = InizioSlot });

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Richieste(ambiente.Db).Handle(new AnnullaRifiutoCommand
                {
                    RichiestaId = richiesta.Id,
                    DecisoreId = ambiente.Destinatario.Id,
                    Istante = PrimaDelloSlot
                }));
            Assert.Equal(StatoRichiesta.Scaduta, ambiente.Db.Richieste.Single().Stato);
        }

        [Fact]
        public async Task Le_richieste_in_attesa_effettiva_contano_nelle_ore_ma_non_in_quelle_confermate()
        {
            using var ambiente = new Ambiente();
            await Crea(ambiente);

            var riepilogo = await ServiziDiTest.Validazione(ambiente.Db).Query(new RiepilogoOreQuery
            {
                DipendenteId = ambiente.Persona.Id,
                Data = Oggi,
                Istante = PrimaDellOggi
            });

            Assert.Equal(0, riepilogo.OreSettimana);
            Assert.Equal(6, riepilogo.OreSettimanaConRichieste);
        }

        [Fact]
        public async Task Le_richieste_ritirate_non_contano_nelle_ore_con_richieste()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            await ServiziDiTest.Richieste(ambiente.Db).Handle(new RitiraRichiestaCommand
            {
                RichiestaId = richiesta.Id,
                RichiedenteId = ambiente.Richiedente.Id,
                Istante = PrimaDelloSlot
            });

            var riepilogo = await ServiziDiTest.Validazione(ambiente.Db).Query(new RiepilogoOreQuery
            {
                DipendenteId = ambiente.Persona.Id,
                Data = Oggi,
                Istante = PrimaDellOggi
            });

            Assert.Equal(0, riepilogo.OreSettimanaConRichieste);
        }

        [Fact]
        public async Task Una_richiesta_non_aggiornata_ma_con_slot_iniziato_non_conta_e_non_si_puo_accettare()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);

            var riepilogo = await ServiziDiTest.Validazione(ambiente.Db).Query(new RiepilogoOreQuery
            {
                DipendenteId = ambiente.Persona.Id,
                Data = Oggi,
                Istante = InizioSlot
            });
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                Accetta(ambiente, richiesta.Id, istante: InizioSlot));

            Assert.Equal(0, riepilogo.OreSettimanaConRichieste);
            Assert.Equal(StatoRichiesta.InAttesa, ambiente.Db.Richieste.Single().Stato);
        }

        [Fact]
        public async Task Scadenza_aggiorna_solo_le_richieste_in_attesa_con_slot_iniziato_e_restituisce_i_dati()
        {
            using var ambiente = new Ambiente();
            var richiestaScaduta = await Crea(ambiente);
            var comandoFuturo = NuovoComando(ambiente, dipendenteId: ambiente.PersonaSenzaTeam.Id);
            comandoFuturo.Data = DataRichiesta.AddDays(1);
            var richiestaFutura = await Crea(ambiente, comandoFuturo);

            var esito = await ServiziDiTest.Richieste(ambiente.Db).Handle(new ScadiRichiesteCommand { Istante = InizioSlot });

            var scaduta = Assert.Single(esito.Richieste);
            Assert.Equal(richiestaScaduta.Id, scaduta.Id);
            Assert.Equal(ambiente.Richiedente.Id, scaduta.RichiedenteId);
            Assert.Equal(ambiente.Destinatario.Id, scaduta.DestinatarioId);
            Assert.Equal(DataRichiesta, scaduta.Data);
            Assert.Equal(SlotRichiesto, scaduta.Slot);
            Assert.Equal(StatoRichiesta.Scaduta, ambiente.Db.Richieste.Single(r => r.Id == richiestaScaduta.Id).Stato);
            Assert.Equal(StatoRichiesta.InAttesa, ambiente.Db.Richieste.Single(r => r.Id == richiestaFutura.Id).Stato);
            Assert.Null(ambiente.Db.Richieste.Single(r => r.Id == richiestaScaduta.Id).DecisoreId);
            Assert.Null(ambiente.Db.Richieste.Single(r => r.Id == richiestaScaduta.Id).DecisaIl);
        }

        [Fact]
        public async Task Scadenza_e_idempotente()
        {
            using var ambiente = new Ambiente();
            await Crea(ambiente);
            var servizio = ServiziDiTest.Richieste(ambiente.Db);

            var prima = await servizio.Handle(new ScadiRichiesteCommand { Istante = InizioSlot });
            var seconda = await servizio.Handle(new ScadiRichiesteCommand { Istante = InizioSlot.AddMinutes(1) });

            Assert.Single(prima.Richieste);
            Assert.Empty(seconda.Richieste);
            Assert.Equal(StatoRichiesta.Scaduta, ambiente.Db.Richieste.Single().Stato);
        }

        [Fact]
        public async Task Una_richiesta_con_istante_uguale_all_inizio_dello_slot_scade()
        {
            using var ambiente = new Ambiente();
            await Crea(ambiente);

            var esito = await ServiziDiTest.Richieste(ambiente.Db).Handle(new ScadiRichiesteCommand { Istante = InizioSlot });

            Assert.Single(esito.Richieste);
        }

        [Fact]
        public async Task Scadenza_non_modifica_richieste_ritirate_o_accettate()
        {
            using var ambiente = new Ambiente();
            var ritirata = await Crea(ambiente);
            await ServiziDiTest.Richieste(ambiente.Db).Handle(new RitiraRichiestaCommand
            {
                RichiestaId = ritirata.Id,
                RichiedenteId = ambiente.Richiedente.Id,
                Istante = PrimaDelloSlot
            });
            var accettata = await Crea(ambiente, NuovoComando(ambiente, dipendenteId: ambiente.PersonaSenzaTeam.Id));
            await Accetta(ambiente, accettata.Id, ambiente.Supervisore.Id);

            var esito = await ServiziDiTest.Richieste(ambiente.Db).Handle(new ScadiRichiesteCommand { Istante = InizioSlot });

            Assert.Empty(esito.Richieste);
            Assert.Equal(StatoRichiesta.Ritirata, ambiente.Db.Richieste.Single(r => r.Id == ritirata.Id).Stato);
            Assert.Equal(StatoRichiesta.Accettata, ambiente.Db.Richieste.Single(r => r.Id == accettata.Id).Stato);
        }

        [Fact]
        public void Seed_aggiunge_richieste_con_date_relative_a_oggi()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            using var db = new PortPlannerDbContext(options);

            DataGenerator.Initialize(db, Oggi);

            var richieste = db.Richieste.ToList();
            Assert.Equal(6, richieste.Count);
            Assert.Equal(Enum.GetValues<StatoRichiesta>().OrderBy(s => s), richieste.Select(r => r.Stato).OrderBy(s => s));

            var richiesta = richieste.Single(r => r.Stato == StatoRichiesta.InAttesa);
            Assert.Equal(Oggi.AddDays(2), richiesta.Data);
            var annullata = richieste.Single(r => r.Stato == StatoRichiesta.Annullata);
            Assert.Equal(Oggi.AddDays(4), annullata.Data);
        }
    }
}
