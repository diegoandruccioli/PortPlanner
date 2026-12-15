using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;
using PortPlanner.Services.Pianificazione;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Tests
{
    // I comandi della pagina 2.0: assegnare, sostituire, rimuovere e annullare un team in uno slot.
    public class ComandiSlotTests : IDisposable
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);

        private readonly DbContextOptions<PortPlannerDbContext> _options = new DbContextOptionsBuilder<PortPlannerDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        private readonly PortPlannerDbContext _contesto;

        public ComandiSlotTests()
        {
            using (var seed = new PortPlannerDbContext(_options))
                DataGenerator.Initialize(seed, Oggi);

            _contesto = new PortPlannerDbContext(_options);
        }

        public void Dispose() => _contesto.Dispose();

        private Guid Barca(string nome) => _contesto.Barche.Single(b => b.Nome == nome).Id;

        private Guid Team(string nome) => _contesto.Team.Single(t => t.Nome == nome).Id;

        // Un comando con un contesto nuovo, come una richiesta web.
        private async Task<EsitoSlotDTO> Esegui(Func<PianificazioneService, Task<EsitoSlotDTO>> comando)
        {
            using var contesto = new PortPlannerDbContext(_options);
            return await comando(new PianificazioneService(contesto, new ValidazioneService(contesto), new RichiesteService(contesto),
                new AssenzeService(contesto), new AvvisiService(contesto)));
        }

        private Task<EsitoSlotDTO> Assegna(string team, string teamAttuale, Slot slot, string barca = "Barca A", int daOggi = 0) =>
            Esegui(s => s.Handle(new AssegnaTeamCommand
            {
                BarcaId = Barca(barca),
                Data = Oggi.AddDays(daOggi),
                Slot = slot,
                TeamId = Team(team),
                TeamAttualeId = teamAttuale == null ? null : Team(teamAttuale),
                Oggi = Oggi
            }));

        private Task<EsitoSlotDTO> Rimuovi(string teamAttuale, Slot slot, int daOggi = 0) =>
            Esegui(s => s.Handle(new RimuoviTeamCommand
            {
                BarcaId = Barca("Barca A"),
                Data = Oggi.AddDays(daOggi),
                Slot = slot,
                TeamAttualeId = teamAttuale == null ? null : Team(teamAttuale),
                Oggi = Oggi
            }));

        private Task<EsitoSlotDTO> Ripristina(TurnoSalvatoDTO precedente, string teamAttuale, Slot slot) =>
            Esegui(s => s.Handle(new RipristinaSlotCommand
            {
                BarcaId = Barca("Barca A"),
                Data = Oggi,
                Slot = slot,
                Precedente = precedente,
                TeamAttualeId = teamAttuale == null ? null : Team(teamAttuale),
                Oggi = Oggi
            }));

        private T Comando<T>(Slot slot, string teamAttuale) where T : ComandoSlot, new() => new()
        {
            BarcaId = Barca("Barca A"),
            Data = Oggi,
            Slot = slot,
            TeamAttualeId = teamAttuale == null ? null : Team(teamAttuale),
            Oggi = Oggi
        };

        private bool Bloccato(Slot slot)
        {
            var barcaId = Barca("Barca A");
            using var contesto = new PortPlannerDbContext(_options);
            return contesto.SlotNonLavorativi.Any(s => s.BarcaId == barcaId && s.Data == Oggi && s.Slot == slot);
        }

        // Il turno com'è salvato, riletto da zero.
        private AssegnazioneTeam Turno(Slot slot, string barca = "Barca A", int daOggi = 0)
        {
            var barcaId = Barca(barca);
            var data = Oggi.AddDays(daOggi);
            using var contesto = new PortPlannerDbContext(_options);
            return contesto.AssegnazioniTeam
                .Include(a => a.Team)
                .Include(a => a.Persone).ThenInclude(p => p.Dipendente).ThenInclude(d => d.Utente)
                .SingleOrDefault(a => a.BarcaId == barcaId && a.Data == data && a.Slot == slot);
        }

        private static string[] Cognomi(AssegnazioneTeam turno) =>
            turno.Persone.Select(p => p.Dipendente.Utente.Cognome).OrderBy(c => c).ToArray();

        private List<Notifica> Notifiche(Guid dipendenteId, TipoNotifica tipo, DateTimeOffset data)
        {
            using var contesto = new PortPlannerDbContext(_options);
            return contesto.Notifiche
                .Where(n => n.DipendenteId == dipendenteId && n.Tipo == tipo && n.Data == data)
                .ToList();
        }

        [Fact]
        public async Task Assegnando_uno_slot_libero_entrano_i_membri_col_ruolo_principale_e_l_origine_e_il_supervisore()
        {
            var esito = await Assegna("Team 3", null, Slot.Dalle12Alle18);

            var turno = Turno(Slot.Dalle12Alle18);
            Assert.Equal("Team 3", turno.Team.Nome);
            Assert.Equal(OrigineAssegnazione.Supervisore, turno.Origine);
            Assert.Null(esito.Precedente);
            Assert.Equal(turno.Persone.Count, esito.NumeroPersone);
            Assert.NotEmpty(turno.Persone);
            Assert.All(turno.Persone, p => Assert.Equal(p.Dipendente.RuoloPrincipale, p.Ruolo));
        }

        [Fact]
        public async Task Chi_lavora_nello_stesso_slot_su_un_altro_sito_resta_fuori()
        {
            // Sulla Barca B alle 12-18 di oggi lavora già mezzo Team 4.
            var altrove = Cognomi(Turno(Slot.Dalle12Alle18, "Barca B"));

            var esito = await Assegna("Team 4", null, Slot.Dalle12Alle18);

            var dentro = Cognomi(Turno(Slot.Dalle12Alle18));
            Assert.Empty(dentro.Intersect(altrove));
            Assert.NotEmpty(dentro);
            Assert.Equal(altrove.Length, esito.Esclusi.Count);
            Assert.All(esito.Esclusi, e => Assert.EndsWith("occupato su Sito 2", e));
        }

        [Fact]
        public async Task Chi_ha_il_contratto_scaduto_o_non_iniziato_resta_fuori()
        {
            var esito = await Assegna("Team 5", null, Slot.Dalle12Alle18);

            Assert.Equal(new[] { "Monti", "Vitale" }, Cognomi(Turno(Slot.Dalle12Alle18)));
            Assert.Equal(new[] { "Laura Basile: contratto non ancora iniziato", "Andrea Pellegrini: contratto scaduto" }, esito.Esclusi);
        }

        [Fact]
        public async Task Il_contratto_prevale_sull_assenza_e_l_ultimo_giorno_di_contratto_vale_ancora()
        {
            var team = _contesto.Team.Include(t => t.Membri).ThenInclude(m => m.Utente).Single(t => t.Nome == "Team 5");
            var monti = team.Membri.Single(m => m.Utente.Cognome == "Monti");
            var vitale = team.Membri.Single(m => m.Utente.Cognome == "Vitale");
            var pellegrini = team.Membri.Single(m => m.Utente.Cognome == "Pellegrini");
            _contesto.Assenze.AddRange(
                new Assenza { DipendenteId = monti.Id, Tipo = TipoAssenza.Malattia, Stato = StatoAssenza.Approvata, Dal = Oggi, Al = Oggi },
                new Assenza { DipendenteId = pellegrini.Id, Tipo = TipoAssenza.Ferie, Stato = StatoAssenza.Approvata, Dal = Oggi, Al = Oggi });
            vitale.DataFineContratto = Oggi;
            _contesto.SaveChanges();

            var esito = await Assegna("Team 5", null, Slot.Dalle12Alle18);

            // Escono in ordine di cognome. Pellegrini ha anche le ferie, ma prima c'è il contratto scaduto.
            Assert.Equal(new[] { "Vitale" }, Cognomi(Turno(Slot.Dalle12Alle18)));
            Assert.Equal(
                new[]
                {
                    "Laura Basile: contratto non ancora iniziato",
                    $"{monti.Utente.Nome} Monti: in malattia",
                    "Andrea Pellegrini: contratto scaduto"
                },
                esito.Esclusi);
        }

        [Fact]
        public async Task Sostituendo_resta_un_solo_team_e_le_persone_di_prima_vengono_tolte()
        {
            var persone = _contesto.AssegnazioniPersone.Count();
            var prima = Turno(Slot.Dalle0Alle6);

            var esito = await Assegna("Team 3", "Team 1", Slot.Dalle0Alle6);

            var dopo = Turno(Slot.Dalle0Alle6);
            Assert.Equal("Team 3", dopo.Team.Nome);
            Assert.Equal(prima.TeamId, esito.Precedente.TeamId);
            Assert.Equal(prima.Persone.Count, esito.Precedente.Persone.Count);
            Assert.Equal(persone - prima.Persone.Count + dopo.Persone.Count, _contesto.AssegnazioniPersone.Count());
        }

        [Fact]
        public async Task In_uno_slot_bloccato_il_team_entra_e_il_blocco_resta()
        {
            await Assegna("Team 3", null, Slot.Dalle18Alle24);

            Assert.NotNull(Turno(Slot.Dalle18Alle24));
            var barcaId = Barca("Barca A");
            Assert.True(_contesto.SlotNonLavorativi.Any(s => s.BarcaId == barcaId && s.Data == Oggi && s.Slot == Slot.Dalle18Alle24));
        }

        [Fact]
        public async Task Rimuovendo_lo_slot_torna_libero_senza_persone_orfane()
        {
            var persone = _contesto.AssegnazioniPersone.Count();
            var prima = Turno(Slot.Dalle6Alle12);

            await Rimuovi("Team 2", Slot.Dalle6Alle12);

            Assert.Null(Turno(Slot.Dalle6Alle12));
            Assert.Equal(persone - prima.Persone.Count, _contesto.AssegnazioniPersone.Count());
        }

        [Fact]
        public async Task Rimuovendo_team_crea_notifica_per_ogni_membro()
        {
            var turno = Turno(Slot.Dalle6Alle12);
            var dipendenti = turno.Persone.Select(p => p.DipendenteId).ToArray();
            var comando = Comando<RimuoviTeamCommand>(Slot.Dalle6Alle12, "Team 2");
            comando.Istante = new DateTimeOffset(2026, 11, 17, 7, 0, 0, TimeSpan.Zero);

            var esito = await Esegui(s => s.Handle(comando));

            foreach (var id in dipendenti)
            {
                var notifica = Assert.Single(Notifiche(id, TipoNotifica.TurnoRimosso, comando.Istante));
                Assert.Equal("Turno tolto", notifica.Titolo);
            }
            Assert.Equal(dipendenti.Length, esito.Precedente.Persone.Count);
        }

        [Fact]
        public async Task Sostituendo_il_team_avvisa_chi_esce_e_chi_entra_e_annullando_le_toglie()
        {
            var uscenti = Turno(Slot.Dalle0Alle6).Persone.Select(p => p.DipendenteId).ToHashSet();

            var esito = await Assegna("Team 3", "Team 1", Slot.Dalle0Alle6);

            var entrati = Turno(Slot.Dalle0Alle6).Persone.Select(p => p.DipendenteId).ToHashSet();
            List<Notifica> Create()
            {
                using var contesto = new PortPlannerDbContext(_options);
                return contesto.Notifiche.Where(n => esito.NotificaIds.Contains(n.Id)).ToList();
            }

            var create = Create();
            Assert.Equal(uscenti.Count + entrati.Count, create.Count);
            Assert.All(create.Where(n => uscenti.Contains(n.DipendenteId)),
                n => Assert.Equal(TipoNotifica.TurnoRimosso, n.Tipo));
            Assert.All(create.Where(n => entrati.Contains(n.DipendenteId)),
                n => Assert.Equal(TipoNotifica.NuovoTurno, n.Tipo));
            Assert.Equal(esito.NotificaIds.Count, esito.NotifichePerDipendente.Values.Sum(ids => ids.Count));

            await Esegui(s => s.Handle(new RipristinaSlotCommand
            {
                BarcaId = Barca("Barca A"), Data = Oggi, Slot = Slot.Dalle0Alle6, Precedente = esito.Precedente,
                TeamAttualeId = Team("Team 3"), Oggi = Oggi, NotificaIds = esito.NotificaIds
            }));

            Assert.Empty(Create());
        }

        // Ripetere «Annulla» con gli stessi id non deve moltiplicare le correzioni delle notifiche già lette.
        [Fact]
        public async Task Ripetendo_l_annullamento_la_correzione_delle_notifiche_lette_resta_una()
        {
            var esito = await Rimuovi("Team 1", Slot.Dalle0Alle6);
            Assert.NotEmpty(esito.NotificaIds);
            using (var contesto = new PortPlannerDbContext(_options))
            {
                foreach (var notifica in contesto.Notifiche.Where(n => esito.NotificaIds.Contains(n.Id)))
                    notifica.Letto = true;
                contesto.SaveChanges();
            }

            Task<EsitoSlotDTO> Annulla(string teamAttuale) => Esegui(s => s.Handle(new RipristinaSlotCommand
            {
                BarcaId = Barca("Barca A"), Data = Oggi, Slot = Slot.Dalle0Alle6, Precedente = esito.Precedente,
                TeamAttualeId = teamAttuale == null ? null : Team(teamAttuale), Oggi = Oggi, NotificaIds = esito.NotificaIds
            }));
            await Annulla(null);
            var dopoIlPrimo = ContaCorrezioni(esito.Precedente.Persone.Select(p => p.DipendenteId));
            await Annulla("Team 1");

            Assert.Equal(esito.Precedente.Persone.Count, dopoIlPrimo);
            Assert.Equal(dopoIlPrimo, ContaCorrezioni(esito.Precedente.Persone.Select(p => p.DipendenteId)));
        }

        private int ContaCorrezioni(IEnumerable<Guid> dipendenteIds)
        {
            using var contesto = new PortPlannerDbContext(_options);
            var ids = dipendenteIds.ToList();
            return contesto.Notifiche.Count(n => ids.Contains(n.DipendenteId)
                && n.Tipo == TipoNotifica.NuovoTurno && n.Dettaglio.EndsWith("ripristinato dopo annullamento"));
        }

        [Fact]
        public async Task Assegnando_un_team_a_uno_slot_libero_avvisa_i_membri_che_entrano()
        {
            var cmd = Comando<AssegnaTeamCommand>(Slot.Dalle12Alle18, null);
            cmd.TeamId = Team("Team 3");
            cmd.Istante = RichiesteTempo.InizioSlot(Oggi, cmd.Slot).AddHours(-1);
            var esito = await Esegui(s => s.Handle(cmd));
            Assert.All(Turno(cmd.Slot).Persone, p => Assert.Equal(cmd.Istante, p.AssegnatoIl));

            var entrati = Turno(Slot.Dalle12Alle18).Persone.Select(p => p.DipendenteId).ToHashSet();
            using var contesto = new PortPlannerDbContext(_options);
            var create = contesto.Notifiche.Where(n => esito.NotificaIds.Contains(n.Id)).ToList();
            Assert.Equal(entrati.Count, create.Count);
            Assert.All(create, n =>
            {
                Assert.Equal(TipoNotifica.NuovoTurno, n.Tipo);
                Assert.EndsWith("Preavviso breve", n.Dettaglio);
            });
            Assert.Equal(entrati, create.Select(n => n.DipendenteId).ToHashSet());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Chi_resta_nello_slot_conserva_la_data_anche_se_null_e_non_riceve_notifiche(bool conData)
        {
            const Slot slot = Slot.Dalle6Alle12;
            var turno = Turno(slot);
            var membro = _contesto.Dipendenti.Single(d => d.Utente.Cognome == "Marini");
            DateTimeOffset? originale = conData ? RichiesteTempo.InizioSlot(Oggi, slot).AddDays(-3) : null;
            _contesto.AssegnazioniPersone.Add(new AssegnazionePersona
            {
                AssegnazioneTeamId = turno.Id, DipendenteId = membro.Id, Ruolo = membro.RuoloPrincipale,
                AssegnatoIl = originale
            });
            await _contesto.SaveChangesAsync();

            var esito = await Assegna("Team 3", "Team 2", slot);
            Assert.Equal(originale, Turno(slot).Persone.Single(p => p.DipendenteId == membro.Id).AssegnatoIl);
            Assert.DoesNotContain(membro.Id, esito.NotifichePerDipendente.Keys);
            Assert.False(await _contesto.Notifiche.AnyAsync(n => esito.NotificaIds.Contains(n.Id) && n.DipendenteId == membro.Id));
        }

        [Fact]
        public async Task Annullando_una_sostituzione_tornano_team_origine_e_persone()
        {
            var prima = Turno(Slot.Dalle6Alle12);
            var esito = await Assegna("Team 3", "Team 2", Slot.Dalle6Alle12);

            await Ripristina(esito.Precedente, "Team 3", Slot.Dalle6Alle12);

            var dopo = Turno(Slot.Dalle6Alle12);
            Assert.All(dopo.Persone, p => Assert.Equal(prima.Persone.Single(x => x.DipendenteId == p.DipendenteId).AssegnatoIl, p.AssegnatoIl));
            Assert.Equal("Team 2", dopo.Team.Nome);
            Assert.Equal(OrigineAssegnazione.Capogruppo, dopo.Origine);
            Assert.Equal(Cognomi(prima), Cognomi(dopo));
        }

        [Fact]
        public async Task Annullando_un_inserimento_lo_slot_torna_libero()
        {
            var esito = await Assegna("Team 3", null, Slot.Dalle12Alle18);

            await Ripristina(esito.Precedente, "Team 3", Slot.Dalle12Alle18);

            Assert.Null(Turno(Slot.Dalle12Alle18));
        }

        [Fact]
        public async Task Annullando_non_rientra_chi_nel_frattempo_e_su_un_altro_sito()
        {
            var esito = await Rimuovi("Team 2", Slot.Dalle6Alle12);
            var spostato = esito.Precedente.Persone[0];
            // Nello stesso slot finisce sulla Barca B.
            var turnoB = Turno(Slot.Dalle6Alle12, "Barca B");
            _contesto.AssegnazioniPersone.Add(new AssegnazionePersona
            {
                AssegnazioneTeamId = turnoB.Id,
                DipendenteId = spostato.DipendenteId,
                Ruolo = spostato.Ruolo
            });
            _contesto.SaveChanges();

            var annullo = await Ripristina(esito.Precedente, null, Slot.Dalle6Alle12);

            Assert.Single(annullo.Esclusi);
            Assert.DoesNotContain(Turno(Slot.Dalle6Alle12).Persone, p => p.DipendenteId == spostato.DipendenteId);
        }

        [Fact]
        public async Task Bloccando_uno_slot_scelto_dal_capogruppo_il_turno_viene_tolto_e_annullando_torna()
        {
            var comando = Comando<BloccaSlotCommand>(Slot.Dalle6Alle12, "Team 2");
            var prima = Cognomi(Turno(Slot.Dalle6Alle12));

            var esito = await Esegui(s => s.Handle(comando));

            Assert.True(Bloccato(Slot.Dalle6Alle12));
            Assert.Null(Turno(Slot.Dalle6Alle12));

            var annullo = Comando<RipristinaSlotCommand>(Slot.Dalle6Alle12, null);
            annullo.Precedente = esito.Precedente;
            annullo.NonLavorativo = esito.EraNonLavorativo;
            await Esegui(s => s.Handle(annullo));

            Assert.False(Bloccato(Slot.Dalle6Alle12));
            Assert.Equal(prima, Cognomi(Turno(Slot.Dalle6Alle12)));
        }

        [Fact]
        public async Task Bloccando_slot_team_notifica_membri()
        {
            var turno = Turno(Slot.Dalle6Alle12);
            var dipendenti = turno.Persone.Select(p => p.DipendenteId).ToArray();
            var comando = Comando<BloccaSlotCommand>(Slot.Dalle6Alle12, "Team 2");
            comando.Istante = new DateTimeOffset(2026, 11, 17, 7, 0, 0, TimeSpan.Zero);

            await Esegui(s => s.Handle(comando));

            foreach (var id in dipendenti)
                Assert.Single(Notifiche(id, TipoNotifica.TurnoRimosso, comando.Istante));
        }

        [Fact]
        public async Task Annullando_blocco_non_letta_la_elimina()
        {
            var comando = Comando<BloccaSlotCommand>(Slot.Dalle6Alle12, "Team 2");
            comando.Istante = new DateTimeOffset(2026, 11, 17, 7, 0, 0, TimeSpan.Zero);
            var esito = await Esegui(s => s.Handle(comando));
            var dipendenteId = esito.Precedente.Persone[0].DipendenteId;
            Assert.Single(Notifiche(dipendenteId, TipoNotifica.TurnoRimosso, comando.Istante));

            var annullo = Comando<RipristinaSlotCommand>(Slot.Dalle6Alle12, null);
            annullo.Precedente = esito.Precedente;
            annullo.NonLavorativo = esito.EraNonLavorativo;
            annullo.NotificaIds = esito.NotificaIds;
            annullo.Istante = comando.Istante.AddHours(1);
            await Esegui(s => s.Handle(annullo));

            Assert.Empty(Notifiche(dipendenteId, TipoNotifica.TurnoRimosso, comando.Istante));
        }

        [Theory]
        [InlineData("persone mancanti")]
        [InlineData("persona vuota")]
        [InlineData("ruolo inesistente")]
        [InlineData("origine inesistente")]
        public async Task Ripristinare_una_fotografia_non_valida_viene_rifiutato_senza_modifiche(string caso)
        {
            var prima = Cognomi(Turno(Slot.Dalle6Alle12));
            var esito = await Esegui(s => s.Handle(Comando<BloccaSlotCommand>(Slot.Dalle6Alle12, "Team 2")));
            var foto = esito.Precedente;
            if (caso == "persone mancanti")
                foto.Persone = null;
            else if (caso == "persona vuota")
                foto.Persone.Add(null);
            else if (caso == "ruolo inesistente")
                foto.Persone[0].Ruolo = (Ruolo)99;
            else
                foto.Origine = (OrigineAssegnazione)99;

            var annullo = Comando<RipristinaSlotCommand>(Slot.Dalle6Alle12, null);
            annullo.Precedente = foto;
            annullo.NonLavorativo = false;

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(annullo)));
            Assert.NotEmpty(prima);
            Assert.Null(Turno(Slot.Dalle6Alle12));
            Assert.True(Bloccato(Slot.Dalle6Alle12));
        }

        [Fact]
        public async Task Ripristina_senza_elenco_di_richieste_funziona()
        {
            var prima = Cognomi(Turno(Slot.Dalle6Alle12));
            var esito = await Esegui(s => s.Handle(Comando<BloccaSlotCommand>(Slot.Dalle6Alle12, "Team 2")));

            var annullo = Comando<RipristinaSlotCommand>(Slot.Dalle6Alle12, null);
            annullo.Precedente = esito.Precedente;
            annullo.NonLavorativo = false;
            annullo.RichiestaIds = null;
            await Esegui(s => s.Handle(annullo));

            Assert.Equal(prima, Cognomi(Turno(Slot.Dalle6Alle12)));
        }

        [Fact]
        public async Task Bloccando_uno_slot_inserito_dal_supervisore_il_turno_resta()
        {
            var comando = Comando<BloccaSlotCommand>(Slot.Dalle0Alle6, "Team 1");

            await Esegui(s => s.Handle(comando));

            Assert.True(Bloccato(Slot.Dalle0Alle6));
            Assert.Equal("Team 1", Turno(Slot.Dalle0Alle6).Team.Nome);
        }

        [Fact]
        public async Task Sbloccando_lo_slot_torna_lavorabile_e_non_si_sblocca_due_volte()
        {
            var comando = Comando<SbloccaSlotCommand>(Slot.Dalle18Alle24, null);

            await Esegui(s => s.Handle(comando));

            Assert.False(Bloccato(Slot.Dalle18Alle24));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(comando)));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(4)]
        public async Task Fuori_dai_giorni_della_barca_non_si_assegna(int daOggi)
        {
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(
                () => Assegna("Team 3", null, Slot.Dalle12Alle18, daOggi: daOggi));
        }

        [Fact]
        public async Task Un_giorno_passato_non_si_modifica()
        {
            var comando = new RimuoviTeamCommand
            {
                BarcaId = Barca("Barca A"),
                Data = Oggi,
                Slot = Slot.Dalle6Alle12,
                TeamAttualeId = Team("Team 2"),
                Oggi = Oggi.AddDays(1)
            };

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Esegui(s => s.Handle(comando)));

            Assert.Equal("I giorni passati non si modificano.", errore.Message);
            Assert.NotNull(Turno(Slot.Dalle6Alle12));
        }

        [Fact]
        public async Task Se_lo_slot_e_cambiato_nel_frattempo_il_comando_viene_rifiutato()
        {
            // Chi comanda crede lo slot libero, ma c'è il Team 2.
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Assegna("Team 3", null, Slot.Dalle6Alle12));

            Assert.Equal("Team 2", Turno(Slot.Dalle6Alle12).Team.Nome);
        }

        [Fact]
        public async Task Non_si_riassegna_lo_stesso_team_e_non_si_rimuove_da_uno_slot_libero()
        {
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Assegna("Team 2", "Team 2", Slot.Dalle6Alle12));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Rimuovi(null, Slot.Dalle12Alle18));
        }

        // Toglie i turni al Team 3 e dà a chi si indica uno slot 6-12 sulla Barca B: nel 12-18 farà 12 ore di fila.
        private void PreparaVincoli(params string[] cognomi)
        {
            using var contesto = new PortPlannerDbContext(_options);
            contesto.AssegnazioniPersone.RemoveRange(contesto.AssegnazioniPersone.Where(p => p.Dipendente.Team.Nome == "Team 3"));

            // Luigi Marini, del Team 3, è a chiamata: dichiara la disponibilità del giorno, così gli unici avvisi
            // di questi test sono quelli delle 12 ore di fila e non quelli dei chiamati.
            var luigi = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Marini");
            contesto.DisponibilitaGiorni.RemoveRange(contesto.DisponibilitaGiorni.Where(d => d.DipendenteId == luigi.Id && d.Data == Oggi));
            contesto.DisponibilitaGiorni.Add(new DisponibilitaGiorno { DipendenteId = luigi.Id, Data = Oggi, Disponibile = true });

            var turno = new AssegnazioneTeam
            {
                BarcaId = Barca("Barca B"),
                Data = Oggi,
                Slot = Slot.Dalle6Alle12,
                TeamId = Team("Team 5")
            };
            foreach (var cognome in cognomi)
                turno.Persone.Add(new AssegnazionePersona
                {
                    DipendenteId = contesto.Dipendenti.Single(d => d.Utente.Cognome == cognome).Id,
                    Ruolo = Ruolo.Operaio
                });
            contesto.AssegnazioniTeam.Add(turno);
            contesto.SaveChanges();
        }

        private List<Avviso> AvvisiDiVincolo()
        {
            using var contesto = new PortPlannerDbContext(_options);
            return contesto.Avvisi.Where(a => a.Tipo == TipoAvvisoInformativo.VincoloContrattualeViolato).ToList();
        }

        private Task<EsitoSlotDTO> AnnullaAssegnazione(EsitoSlotDTO esito, List<Guid> avvisiIds) =>
            Esegui(s => s.Handle(new RipristinaSlotCommand
            {
                BarcaId = Barca("Barca A"),
                Data = Oggi,
                Slot = Slot.Dalle12Alle18,
                Precedente = esito.Precedente,
                TeamAttualeId = Team("Team 3"),
                AvvisiIds = avvisiIds,
                Oggi = Oggi
            }));

        [Fact]
        public async Task Inserendo_un_team_c_e_un_avviso_per_ogni_membro_con_un_vincolo_violato()
        {
            PreparaVincoli("Villa", "Gallo");

            var esito = await Assegna("Team 3", null, Slot.Dalle12Alle18);

            var avvisi = AvvisiDiVincolo();
            Assert.Equal(2, avvisi.Count);
            var capogruppo = _contesto.Team.Single(t => t.Nome == "Team 3").CapogruppoId;
            Assert.All(avvisi, a => Assert.Equal(capogruppo, a.CapogruppoId));
            Assert.All(avvisi, a => Assert.StartsWith("Mar 17 nov · Slot 12 – 18 · Barca A. 12 h di lavoro consecutive", a.Dettaglio));
            Assert.Equal(avvisi.Select(a => a.Id).Order(), esito.AvvisiIds.Order());
            Assert.Equal(new[] { "A. Gallo (Team 3)" }, esito.CapigruppoAvvisati);
        }

        [Fact]
        public async Task Chi_resta_fuori_dallo_slot_non_produce_avvisi_di_vincolo()
        {
            PreparaVincoli();

            var esito = await Assegna("Team 3", null, Slot.Dalle12Alle18);

            Assert.Empty(AvvisiDiVincolo());
            Assert.Empty(esito.AvvisiIds);
            Assert.Empty(esito.CapigruppoAvvisati);
        }

        [Fact]
        public async Task Annullando_l_inserimento_si_ritirano_gli_avvisi_di_vincolo_e_nessun_altro()
        {
            PreparaVincoli("Villa");
            var altro = _contesto.Avvisi.First().Id;
            var tutti = _contesto.Avvisi.Count();
            var esito = await Assegna("Team 3", null, Slot.Dalle12Alle18);

            await AnnullaAssegnazione(esito, esito.AvvisiIds.Append(altro).ToList());

            Assert.Null(Turno(Slot.Dalle12Alle18));
            Assert.Empty(AvvisiDiVincolo());
            Assert.Equal(tutti, _contesto.Avvisi.Count());
        }

        [Fact]
        public async Task Annullando_non_si_ritirano_i_vincoli_di_altri_capigruppo()
        {
            PreparaVincoli("Villa");
            var estraneo = new Avviso
            {
                CapogruppoId = _contesto.Team.Single(t => t.Nome == "Team 1").CapogruppoId.Value,
                Tipo = TipoAvvisoInformativo.VincoloContrattualeViolato,
                Titolo = "Avviso di un altro team",
                Dettaglio = "Non va toccato."
            };
            _contesto.Avvisi.Add(estraneo);
            _contesto.SaveChanges();
            var esito = await Assegna("Team 3", null, Slot.Dalle12Alle18);

            await AnnullaAssegnazione(esito, esito.AvvisiIds.Append(estraneo.Id).ToList());

            Assert.Equal(estraneo.Id, Assert.Single(AvvisiDiVincolo()).Id);
        }

        [Fact]
        public async Task Ripristina_senza_elenco_di_avvisi_funziona()
        {
            PreparaVincoli("Villa");
            var esito = await Assegna("Team 3", null, Slot.Dalle12Alle18);

            await AnnullaAssegnazione(esito, null);

            Assert.Null(Turno(Slot.Dalle12Alle18));
            Assert.Single(AvvisiDiVincolo());
        }
    }
}
