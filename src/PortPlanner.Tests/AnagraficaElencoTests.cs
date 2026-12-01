using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;
using PortPlanner.Web.Areas.Supervisore;

namespace PortPlanner.Tests
{
    public class AnagraficaElencoTests
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);

        private static PortPlannerDbContext ContestoConSeed()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            var contesto = new PortPlannerDbContext(options);
            DataGenerator.Initialize(contesto, Oggi);
            return contesto;
        }

        private static AnagraficaService Servizio(PortPlannerDbContext contesto) =>
            new(contesto, new ValidazioneService(contesto));

        private static ElencoDipendentiQuery QueryBase() => new() { Oggi = Oggi };

        private static async Task<ElencoDipendentiDTO> Elenco(PortPlannerDbContext contesto, ElencoDipendentiQuery qry = null) =>
            await Servizio(contesto).Query(qry ?? QueryBase());

        [Theory]
        [InlineData("", null, null)]
        [InlineData("*:Valida", null, StatoFiltroPatente.Valida)]
        [InlineData("Gru:*", TipoPatente.Gru, null)]
        [InlineData("Gru:SenzaPatente", TipoPatente.Gru, StatoFiltroPatente.SenzaPatente)]
        [InlineData("Muletto:Scaduta", TipoPatente.Muletto, StatoFiltroPatente.Scaduta)]
        [InlineData("*:SenzaPatente", null, StatoFiltroPatente.SenzaPatente)]
        [InlineData("Gru:999", null, null)]
        public void Filtro_patente_composto_mantiene_tipo_e_stato(string filtro, TipoPatente? tipoAtteso, StatoFiltroPatente? statoAtteso)
        {
            var (tipo, stato) = UtentiIndexViewModel.DecodificaFiltroPatente(filtro);

            Assert.Equal(tipoAtteso, tipo);
            Assert.Equal(statoAtteso, stato);
        }

        [Fact]
        public async Task Paginazione_fissa_a_dieci_e_pagina_richiesta_limitata()
        {
            using var contesto = ContestoConSeed();
            var prima = await Elenco(contesto);
            var seconda = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, Pagina = 2 });
            var ultima = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, Pagina = 99 });

            Assert.Equal(25, prima.TotaleElementi);
            Assert.Equal(25, prima.NumeroTotaleLavoratori);
            Assert.Equal(1, prima.NumeroSenzaTeam);
            Assert.Equal(3, prima.NumeroPagine);
            Assert.Equal(10, prima.Dipendenti.Count);
            Assert.Equal(10, seconda.Dipendenti.Count);
            Assert.Equal(3, ultima.Pagina);
            Assert.Equal(5, ultima.Dipendenti.Count);
        }

        [Fact]
        public async Task Conteggio_risultati_filtrati_mantiene_il_totale_iniziale_dei_lavoratori()
        {
            using var contesto = ContestoConSeed();
            var filtrati = await Elenco(contesto, new ElencoDipendentiQuery
            {
                Oggi = Oggi,
                Ricerca = "Giorgio Neri"
            });

            Assert.Equal(1, filtrati.TotaleElementi);
            Assert.Equal(25, filtrati.NumeroTotaleLavoratori);
        }

        [Theory]
        [InlineData("sara", "Fontana")]
        [InlineData("FONTANA", "Fontana")]
        [InlineData("Sara Fontana", "Fontana")]
        [InlineData("  sara   fontana ", "Fontana")]
        public async Task Ricerca_per_nome_cognome_e_nome_completo(string ricerca, string cognomeAtteso)
        {
            using var contesto = ContestoConSeed();
            var elenco = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, Ricerca = ricerca });

            Assert.Single(elenco.Dipendenti);
            Assert.Equal(cognomeAtteso, elenco.Dipendenti[0].Cognome);
        }

        [Fact]
        public async Task Filtri_team_ruolo_contratto_e_ruolo_operaio_implicitamente_disponibile()
        {
            using var contesto = ContestoConSeed();
            var team = contesto.Team.OrderBy(t => t.Nome).First();
            var colTeam = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, TeamId = team.Id });
            var senzaTeam = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, SenzaTeam = true });
            var operaio = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, Ruolo = Ruolo.Operaio });
            var chiamata = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, TipoContratto = TipoContratto.AChiamata });

            Assert.All(colTeam.Dipendenti, d => Assert.Equal(team.Id, d.TeamId));
            Assert.Single(senzaTeam.Dipendenti);
            Assert.Null(senzaTeam.Dipendenti[0].TeamId);
            Assert.Equal(25, operaio.TotaleElementi);
            Assert.All(operaio.Dipendenti, d =>
            {
                if (d.Ruoli[0] != Ruolo.Operaio)
                    Assert.DoesNotContain(Ruolo.Operaio, d.Ruoli);
            });
            var operaioPrincipale = await Elenco(contesto, new ElencoDipendentiQuery
            {
                Oggi = Oggi, Ricerca = "Marta Pini", Ruolo = Ruolo.Operaio
            });
            Assert.Contains(Ruolo.Operaio, operaioPrincipale.Dipendenti.Single().Ruoli);
            Assert.Single(chiamata.Dipendenti);
            Assert.Equal("Marini", chiamata.Dipendenti[0].Cognome);
        }

        [Fact]
        public async Task Ruolo_aggiuntivo_e_filtri_patente_distinguono_tipo_stato_e_assenza()
        {
            using var contesto = ContestoConSeed();
            var giorgio = await Elenco(contesto, new ElencoDipendentiQuery
            {
                Oggi = Oggi, Ricerca = "Giorgio Neri", Ruolo = Ruolo.Gruista
            });
            var patenteGruScaduta = await Elenco(contesto, new ElencoDipendentiQuery
            {
                Oggi = Oggi, TipoPatente = TipoPatente.Muletto, StatoPatente = StatoFiltroPatente.Scaduta
            });
            var patenteMulettoInScadenza = await Elenco(contesto, new ElencoDipendentiQuery
            {
                Oggi = Oggi, TipoPatente = TipoPatente.Gru, StatoPatente = StatoFiltroPatente.InScadenza
            });
            var senzaGru = await Elenco(contesto, new ElencoDipendentiQuery
            {
                Oggi = Oggi, TipoPatente = TipoPatente.Gru, StatoPatente = StatoFiltroPatente.SenzaPatente
            });
            var mulettoValido = await Elenco(contesto, new ElencoDipendentiQuery
            {
                Oggi = Oggi, TipoPatente = TipoPatente.Muletto, StatoPatente = StatoFiltroPatente.Valida
            });
            var senzaPatente = await Elenco(contesto, new ElencoDipendentiQuery
            {
                Oggi = Oggi, StatoPatente = StatoFiltroPatente.SenzaPatente
            });

            Assert.Single(giorgio.Dipendenti);
            Assert.Contains(Ruolo.Gruista, giorgio.Dipendenti[0].Ruoli);
            Assert.DoesNotContain(Ruolo.Operaio, giorgio.Dipendenti[0].Ruoli);
            Assert.Single(patenteGruScaduta.Dipendenti);
            Assert.Equal("Neri", patenteGruScaduta.Dipendenti[0].Cognome);
            Assert.Single(patenteMulettoInScadenza.Dipendenti);
            Assert.Contains(senzaGru.Dipendenti, d => d.Cognome == "Fiore");
            Assert.Contains(mulettoValido.Dipendenti, d => d.Cognome == "Marini");
            Assert.Equal(contesto.Dipendenti.Count(d => !d.Patenti.Any()), senzaPatente.TotaleElementi);
            Assert.All(senzaPatente.Dipendenti, d => Assert.Empty(d.Patenti));
        }

        [Fact]
        public async Task Ordine_predefinito_per_cognome_e_nome_e_ordinamento_decrescente()
        {
            using var contesto = ContestoConSeed();
            var asc = await Elenco(contesto);
            var desc = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, Decrescente = true });
            var cognomi = asc.Dipendenti.Select(d => d.Cognome).ToList();

            Assert.Equal(cognomi.OrderBy(c => c, StringComparer.Ordinal), cognomi);
            Assert.Equal("Vitale", desc.Dipendenti[0].Cognome);
            Assert.All(asc.TeamDisponibili, t => Assert.True(t.NumeroLavoratori > 0));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Lavoratori_senza_team_restano_in_fondo(bool decrescente)
        {
            using var contesto = ContestoConSeed();
            var tutteLePagine = await TuttiIrisultati(contesto, OrdinamentoDipendenti.Team, decrescente);
            Assert.Null(tutteLePagine[^1].TeamId);
            Assert.All(tutteLePagine.Take(tutteLePagine.Count - 1), d => Assert.NotNull(d.TeamId));
        }

        [Fact]
        public async Task Ordinamento_di_ogni_colonna_e_deterministico_con_valori_duplicati()
        {
            using var contesto = ContestoConSeed();
            var nonOrdinati = await TuttiIrisultati(contesto, OrdinamentoDipendenti.Cognome, false);

            Assert.Contains(nonOrdinati.GroupBy(d => d.Ruoli[0]), g => g.Count() > 1);
            Assert.Contains(nonOrdinati.GroupBy(d => d.TeamId), g => g.Count() > 1);
            Assert.Contains(nonOrdinati.GroupBy(d => d.Patenti.FirstOrDefault()?.Stato), g => g.Count() > 1);

            foreach (var ordinamento in Enum.GetValues<OrdinamentoDipendenti>())
            foreach (var decrescente in new[] { false, true })
            {
                var effettivi = await TuttiIrisultati(contesto, ordinamento, decrescente);
                var attesi = OrdinaAtteso(nonOrdinati, ordinamento, decrescente);
                Assert.Equal(attesi.Select(d => d.Id), effettivi.Select(d => d.Id));
            }
        }

        [Fact]
        public async Task Pagine_consecutive_sono_disgiunte_e_coprono_tutti_i_lavoratori()
        {
            using var contesto = ContestoConSeed();
            var prima = await Elenco(contesto);
            var seconda = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, Pagina = 2 });
            var terza = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, Pagina = 3 });
            var idPrima = prima.Dipendenti.Select(d => d.Id).ToHashSet();
            var idSeconda = seconda.Dipendenti.Select(d => d.Id).ToHashSet();
            var idTerza = terza.Dipendenti.Select(d => d.Id).ToHashSet();

            Assert.Empty(idPrima.Intersect(idSeconda));
            Assert.Empty(idPrima.Intersect(idTerza));
            Assert.Empty(idSeconda.Intersect(idTerza));
            Assert.Equal(25, idPrima.Union(idSeconda).Union(idTerza).Count());
        }

        [Fact]
        public async Task Avvisi_anagrafici_segnalano_patenti_e_date_contrattuali_anomale()
        {
            using var contesto = ContestoConSeed();
            var avvisi = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, SoloConAvvisi = true });
            var cognomi = avvisi.Dipendenti.Select(d => d.Cognome).ToHashSet();

            Assert.Contains("Neri", cognomi); // Patente scaduta.
            Assert.Contains("Testa", cognomi); // Patente in scadenza.
            Assert.Contains("Pellegrini", cognomi); // Contratto terminato.
            Assert.Contains("Basile", cognomi); // Contratto non ancora iniziato.
            Assert.All(avvisi.Dipendenti, d => Assert.True(d.HaAnomaliaAnagrafica));
            var testa = avvisi.Dipendenti.Single(d => d.Cognome == "Testa");
            Assert.Contains(testa.AnomalieAnagrafiche, a => a.StartsWith("Patente gru in scadenza il "));
        }

        [Fact]
        public async Task Avvisi_turni_riutilizzano_ValidazioneService_e_filtro_mostra_solo_interessati()
        {
            using var contesto = ContestoConSeed();
            var conAvvisi = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, ConAvvisiSuiTurni = true });
            var neri = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, Ricerca = "Giorgio Neri" });

            Assert.Single(neri.Dipendenti);
            Assert.True(neri.Dipendenti[0].NumeroAvvisiTurni > 0);
            Assert.NotEmpty(conAvvisi.Dipendenti);
            Assert.All(conAvvisi.Dipendenti, d => Assert.True(d.NumeroAvvisiTurni > 0));
        }

        [Fact]
        public async Task Conteggio_avvisi_corrisponde_agli_avvisi_distinti_e_non_aumenta_con_assegnazione_duplicata()
        {
            using var contesto = ContestoConSeed();
            var neri = contesto.Dipendenti.Include(d => d.Utente).Single(d => d.Utente.Cognome == "Neri");
            var assegnazioni = contesto.AssegnazioniPersone.Include(p => p.AssegnazioneTeam)
                .Where(p => p.DipendenteId == neri.Id && !p.NonSvolto
                    && p.AssegnazioneTeam.Data >= Oggi && p.AssegnazioneTeam.Data < Oggi.AddDays(7))
                .Select(p => new { p.AssegnazioneTeam.Data, p.AssegnazioneTeam.Slot })
                .ToList()
                .Select(p => (p.Data, p.Slot))
                .Distinct().ToList();
            var validazione = new ValidazioneService(contesto);
            var attesi = new HashSet<TipoAvviso>();
            foreach (var turno in assegnazioni)
            {
                var esito = await validazione.Query(new ValutaTurnoQuery
                {
                    DipendenteId = neri.Id,
                    Data = turno.Data,
                    Slot = turno.Slot,
                    Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6).AddHours(-1)
                });
                foreach (var avviso in esito.Avvisi)
                    attesi.Add(avviso.Tipo);
            }
            if (assegnazioni.Count > 0)
            {
                var riepilogo = await validazione.Query(new RiepilogoVincoliQuery
                {
                    DipendenteId = neri.Id,
                    Data = Oggi,
                    Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6).AddHours(-1)
                });
                if (riepilogo.Righe.Single(r => r.Tipo == TipoAvviso.StraordinariAnnui).Avvisi.Count > 0)
                    attesi.Add(TipoAvviso.StraordinariAnnui);
            }

            var qry = new ElencoDipendentiQuery { Oggi = Oggi, Ricerca = "Giorgio Neri" };
            var prima = (await Elenco(contesto, qry)).Dipendenti.Single();
            Assert.Equal(attesi.Count, prima.NumeroAvvisiTurni);

            var turnoDuplicato = contesto.AssegnazioniPersone
                .Include(p => p.AssegnazioneTeam)
                .First(p => p.DipendenteId == neri.Id && !p.NonSvolto
                    && p.AssegnazioneTeam.Data >= Oggi && p.AssegnazioneTeam.Data < Oggi.AddDays(7));
            contesto.AssegnazioniPersone.Add(new AssegnazionePersona
            {
                DipendenteId = neri.Id,
                AssegnazioneTeamId = turnoDuplicato.AssegnazioneTeamId,
                Ruolo = turnoDuplicato.Ruolo
            });
            await contesto.SaveChangesAsync();

            var dopoDuplicato = (await Elenco(contesto, qry)).Dipendenti.Single();
            Assert.Equal(prima.NumeroAvvisiTurni, dopoDuplicato.NumeroAvvisiTurni);
        }

        [Fact]
        public async Task Conteggio_turni_conta_una_regola_una_volta_con_testi_diversi_per_settimana()
        {
            using var contesto = ContestoConSeed();
            var dipendente = contesto.Dipendenti.Include(d => d.Utente).Single(d => d.Utente.Cognome == "Neri");
            dipendente.TipoContratto = TipoContratto.AContratto;
            dipendente.OreSettimanali = 38;

            var assegnazioniPrecedenti = contesto.AssegnazioniPersone
                .Where(p => p.DipendenteId == dipendente.Id)
                .ToList();
            contesto.AssegnazioniPersone.RemoveRange(assegnazioniPrecedenti);

            var barca = contesto.Barche.First();
            var team = contesto.Team.First();
            var turni = new List<(DateOnly Data, Slot Slot)>();
            for (var giorno = 0; giorno < 140; giorno++)
            {
                if ((giorno + 1) % 8 == 0)
                    continue;

                var data = Oggi.AddDays(giorno);
                turni.Add((data, Slot.Dalle6Alle12));
                var assegnazione = new AssegnazioneTeam
                {
                    Barca = barca,
                    Team = team,
                    Data = data,
                    Slot = Slot.Dalle6Alle12,
                    Origine = OrigineAssegnazione.Supervisore
                };
                assegnazione.Persone.Add(new AssegnazionePersona
                {
                    Dipendente = dipendente,
                    Ruolo = dipendente.RuoloPrincipale
                });
                contesto.AssegnazioniTeam.Add(assegnazione);
            }
            await contesto.SaveChangesAsync();

            var validazione = new ValidazioneService(contesto);
            var testiOreSettimanali = turni
                .SelectMany(t => RegoleContrattuali.ValutaOreERiposi(
                    new DatiContratto(TipoContratto.AContratto, 38), turni, t.Data, t.Slot))
                .Where(a => a.Tipo == TipoAvviso.OreSettimanali)
                .Select(a => a.Testo)
                .Distinct()
                .ToList();

            Assert.True(testiOreSettimanali.Count > 1);
            var tipiOreSettimanali = turni
                .SelectMany(t => RegoleContrattuali.ValutaOreERiposi(
                    new DatiContratto(TipoContratto.AContratto, 38), turni, t.Data, t.Slot))
                .Where(a => a.Tipo == TipoAvviso.OreSettimanali)
                .Select(a => a.Tipo)
                .Distinct()
                .ToList();
            Assert.Single(tipiOreSettimanali);

            var conteggio = await validazione.Query(new ConteggioAvvisiTurniQuery
            {
                DipendenteIds = new List<Guid> { dipendente.Id },
                Dal = Oggi,
                FinoEsclusa = Oggi.AddDays(140),
                DataRiepilogo = Oggi
            });
            Assert.Equal(2, conteggio.Single().NumeroAvvisi);
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(6, true)]
        [InlineData(7, false)]
        public async Task Finestra_turni_include_oggi_e_il_sesto_giorno_ma_esclude_il_settimo(int offset, bool atteso)
        {
            using var contesto = ContestoConSeed();
            var neriId = contesto.Dipendenti.Include(d => d.Utente).Single(d => d.Utente.Cognome == "Neri").Id;
            var turniNeri = contesto.AssegnazioniPersone.Include(p => p.AssegnazioneTeam)
                .Where(p => p.DipendenteId == neriId).ToList();
            Assert.True(turniNeri.Count >= 2);
            foreach (var turno in turniNeri)
                turno.AssegnazioneTeam.Data = Oggi.AddDays(offset);
            await contesto.SaveChangesAsync();

            var elenco = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, Ricerca = "Giorgio Neri" });
            var neri = elenco.Dipendenti.Single(d => d.Id == neriId);
            Assert.Equal(atteso, neri.NumeroAvvisiTurni > 0);
        }

        [Fact]
        public async Task Regole_non_implementate_per_chiamata_non_vengono_dichiarate_verificate()
        {
            using var contesto = ContestoConSeed();
            var luigi = contesto.Dipendenti.Include(d => d.Utente).Single(d => d.Utente.Cognome == "Marini");
            var assegnazioniLuigi = contesto.AssegnazioniPersone.Include(p => p.AssegnazioneTeam)
                .Where(p => p.DipendenteId == luigi.Id).OrderBy(p => p.AssegnazioneTeam.Data).ToList();
            Assert.True(assegnazioniLuigi.Count >= 2);

            // Due turni distanti nello stesso giorno: la validazione attuale non implementa il limite
            // di un turno al giorno per i chiamati.
            assegnazioniLuigi[0].AssegnazioneTeam.Data = Oggi.AddDays(1);
            assegnazioniLuigi[0].AssegnazioneTeam.Slot = Slot.Dalle0Alle6;
            assegnazioniLuigi[1].AssegnazioneTeam.Data = Oggi.AddDays(1);
            assegnazioniLuigi[1].AssegnazioneTeam.Slot = Slot.Dalle18Alle24;
            await contesto.SaveChangesAsync();

            Assert.Equal(TipoContratto.AChiamata, luigi.TipoContratto);
            var elencoLuigi = await Elenco(contesto, new ElencoDipendentiQuery { Oggi = Oggi, Ricerca = "Luigi Marini" });
            Assert.Single(elencoLuigi.Dipendenti);
            Assert.Equal(0, elencoLuigi.Dipendenti[0].NumeroAvvisiTurni);
            var filtrati = await Elenco(contesto, new ElencoDipendentiQuery
            {
                Oggi = Oggi, Ricerca = "Luigi Marini", ConAvvisiSuiTurni = true
            });
            Assert.Equal(0, filtrati.TotaleElementi);

            // Non esiste un'entità o una proprietà di dominio per le disponibilità: non è possibile
            // produrre né testare una violazione di disponibilità con i dati oggi disponibili.
            Assert.DoesNotContain(contesto.Model.GetEntityTypes(), t => t.ClrType.Name.Contains("Disponibilita", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(typeof(Dipendente).GetProperties(), p => p.Name.Contains("Disponibilita", StringComparison.OrdinalIgnoreCase));
        }

        private static async Task<List<DipendenteElencoDTO>> TuttiIrisultati(PortPlannerDbContext contesto,
            OrdinamentoDipendenti ordinamento, bool decrescente)
        {
            var risultati = new List<DipendenteElencoDTO>();
            for (var pagina = 1; ; pagina++)
            {
                var elenco = await Elenco(contesto, new ElencoDipendentiQuery
                {
                    Oggi = Oggi, Pagina = pagina, Ordinamento = ordinamento, Decrescente = decrescente
                });
                risultati.AddRange(elenco.Dipendenti);
                if (pagina >= elenco.NumeroPagine)
                    return risultati;
            }
        }

        private static List<DipendenteElencoDTO> OrdinaAtteso(List<DipendenteElencoDTO> righe,
            OrdinamentoDipendenti ordinamento, bool decrescente) => ordinamento switch
        {
            OrdinamentoDipendenti.Ruolo => (decrescente
                    ? righe.OrderByDescending(d => d.Ruoli[0])
                    : righe.OrderBy(d => d.Ruoli[0]))
                .ThenBy(d => d.Cognome).ThenBy(d => d.Nome).ThenBy(d => d.Id).ToList(),
            OrdinamentoDipendenti.Team => (decrescente
                    ? righe.OrderBy(d => d.TeamNome == null).ThenByDescending(d => d.TeamNome)
                    : righe.OrderBy(d => d.TeamNome == null).ThenBy(d => d.TeamNome))
                .ThenBy(d => d.Cognome).ThenBy(d => d.Nome).ThenBy(d => d.Id).ToList(),
            OrdinamentoDipendenti.Patente => (decrescente
                    ? righe.OrderByDescending(PrioritaPatenti)
                    : righe.OrderBy(PrioritaPatenti))
                .ThenBy(d => d.Cognome).ThenBy(d => d.Nome).ThenBy(d => d.Id).ToList(),
            _ => (decrescente
                    ? righe.OrderByDescending(d => d.Cognome).ThenByDescending(d => d.Nome)
                    : righe.OrderBy(d => d.Cognome).ThenBy(d => d.Nome))
                .ThenBy(d => d.Id).ToList()
        };

        private static (int Gru, int Muletto) PrioritaPatenti(DipendenteElencoDTO dipendente) =>
            (PrioritaPatente(dipendente, TipoPatente.Gru), PrioritaPatente(dipendente, TipoPatente.Muletto));

        private static int PrioritaPatente(DipendenteElencoDTO dipendente, TipoPatente tipo)
        {
            var patente = dipendente.Patenti.SingleOrDefault(p => p.Tipo == tipo);
            if (patente == null) return 3;
            return patente.Stato switch
            {
                StatoPatente.Valida => 0,
                StatoPatente.InScadenza => 1,
                StatoPatente.Scaduta => 2,
                _ => 3
            };
        }
    }
}
