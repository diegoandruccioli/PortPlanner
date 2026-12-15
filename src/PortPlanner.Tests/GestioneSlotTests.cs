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
    // La pagina 2.1: persone dello slot per ruolo e candidati da aggiungere.
    public class GestioneSlotTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;

        private static PianificazioneService Servizio(PortPlannerDbContext contesto) =>
            new(contesto, new ValidazioneService(contesto), new RichiesteService(contesto),
                new AssenzeService(contesto), new AvvisiService(contesto));

        private static Guid Barca(PortPlannerDbContext contesto, string nome) => contesto.Barche.Single(b => b.Nome == nome).Id;

        private static Task<GestioneSlotDTO> Pagina(PortPlannerDbContext contesto, Slot slot, int daOggi = 0, string barca = "Barca A") =>
            Servizio(contesto).Query(new GestioneSlotQuery { BarcaId = Barca(contesto, barca), Data = Oggi.AddDays(daOggi), Slot = slot });

        private static Task<CandidatiSlotDTO> Candidati(PortPlannerDbContext contesto, Ruolo ruolo, Slot slot = Slot.Dalle6Alle12, int anticipo = 24) =>
            Servizio(contesto).Query(new CandidatiSlotQuery
            {
                BarcaId = Barca(contesto, "Barca A"),
                Data = Oggi,
                Slot = slot,
                Ruolo = ruolo,
                Istante = RichiesteTempo.InizioSlot(Oggi, slot).AddHours(-anticipo)
            });

        private static IEnumerable<CandidatoDTO> Tutti(CandidatiSlotDTO candidati) => candidati.Membri.Concat(candidati.AltriTeam);

        [Fact]
        public async Task Le_sezioni_sono_sempre_tre_e_contengono_le_persone_dello_slot()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var pagina = await Pagina(contesto, Slot.Dalle6Alle12);

            Assert.Equal("Team 2", pagina.TeamNome);
            Assert.Equal("Sito 1", pagina.SitoNome);
            Assert.Equal(new[] { Ruolo.Gruista, Ruolo.Muletista, Ruolo.Operaio }, pagina.Sezioni.Select(s => s.Ruolo));

            var attese = contesto.AssegnazioniPersone.Count(p => p.AssegnazioneTeam.BarcaId == pagina.BarcaId
                && p.AssegnazioneTeam.Data == Oggi && p.AssegnazioneTeam.Slot == Slot.Dalle6Alle12);
            Assert.Equal(attese, pagina.Sezioni.Sum(s => s.Persone.Count));
        }

        [Fact]
        public async Task Il_capogruppo_e_la_patente_scaduta_si_vedono()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var persone = (await Pagina(contesto, Slot.Dalle6Alle12)).Sezioni.SelectMany(s => s.Persone).ToList();

            Assert.True(persone.Single(p => p.Nome == "Anna Conti").Capogruppo);
            var neri = persone.Single(p => p.Nome == "Giorgio Neri");
            Assert.Equal(StatoPatente.Scaduta, neri.Patente.Stato);
            Assert.Contains(neri.Anomalie, a => a.StartsWith("Patente muletto scaduta"));
        }

        [Fact]
        public async Task Uno_slot_senza_team_non_ha_team_ne_sezioni()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var pagina = await Pagina(contesto, Slot.Dalle12Alle18);

            Assert.Null(pagina.TeamId);
            Assert.Empty(pagina.Sezioni);
        }

        [Fact]
        public async Task Fuori_dai_giorni_della_barca_la_pagina_non_esiste()
        {
            using var contesto = ContestoDiTest.ConSeed();

            Assert.Null(await Pagina(contesto, Slot.Dalle6Alle12, daOggi: -30));
        }

        [Fact]
        public async Task I_membri_sono_quelli_del_team_dello_slot_e_gli_altri_stanno_a_parte()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var team = contesto.Team.Single(t => t.Nome == "Team 2").Id;

            var candidati = await Candidati(contesto, Ruolo.Gruista);

            var membri = contesto.Dipendenti.Where(d => d.TeamId == team).Select(d => d.Id).ToList();
            Assert.Equal(membri.OrderBy(id => id), candidati.Membri.Select(c => c.Id).OrderBy(id => id));
            Assert.Equal(contesto.Dipendenti.Count() - membri.Count, candidati.AltriTeam.Count);
        }

        [Fact]
        public async Task Fuori_competenza_senza_patente_o_con_avvisi_si_finisce_tra_i_meno_adatti()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var candidati = Tutti(await Candidati(contesto, Ruolo.Gruista)).Where(c => c.Disponibile && c.Assenza == null).ToList();

            Assert.All(candidati.Where(c => c.Gruppo == GruppoCandidato.Adatto), c =>
            {
                Assert.Null(c.FuoriCompetenza);
                Assert.True(c.Patente.Posseduta && c.Patente.Stato != StatoPatente.Scaduta);
                Assert.Empty(c.Avvisi);
                Assert.Empty(c.AvvisiForti);
            });
            Assert.Contains(candidati, c => c.FuoriCompetenza != null && c.Gruppo == GruppoCandidato.MenoAdatto);
            Assert.Contains(candidati, c => c.Gruppo == GruppoCandidato.Adatto);
        }

        [Fact]
        public async Task Il_preavviso_sposta_i_candidati_a_contratto_tra_i_meno_adatti()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var prima = await Candidati(contesto, Ruolo.Operaio);
            var id = prima.AltriTeam.First(c => c.Gruppo == GruppoCandidato.Adatto && c.OreMancanti.HasValue).Id;
            var dopo = await Candidati(contesto, Ruolo.Operaio, anticipo: 23);
            var candidato = dopo.AltriTeam.Single(c => c.Id == id);
            Assert.True(candidato.Disponibile);
            Assert.StartsWith("Preavviso breve", Assert.Single(candidato.Avvisi));
            Assert.Empty(candidato.AvvisiForti);
            Assert.Equal(GruppoCandidato.MenoAdatto, candidato.Gruppo);
            Assert.Equal(dopo.AltriTeam.OrderBy(c => c.Gruppo), dopo.AltriTeam);
        }

        [Fact]
        public async Task Le_sezioni_dell_elenco_seguono_l_ordine_adatti_meno_adatti_assenti_non_disponibili()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var candidati = await Candidati(contesto, Ruolo.Muletista);

            foreach (var elenco in new[] { candidati.Membri, candidati.AltriTeam })
                Assert.Equal(elenco.Select(c => c.Gruppo).OrderBy(g => g), elenco.Select(c => c.Gruppo));
        }

        [Fact]
        public async Task Per_operaio_sono_candidati_tutti()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var candidati = await Candidati(contesto, Ruolo.Operaio);

            Assert.Equal(contesto.Dipendenti.Count(), Tutti(candidati).Count());
        }

        [Fact]
        public async Task Chi_e_gia_nello_slot_non_si_puo_scegliere_e_va_in_fondo()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var candidati = await Candidati(contesto, Ruolo.Muletista);

            var neri = candidati.Membri.Single(c => c.Nome == "Giorgio Neri");
            Assert.False(neri.Disponibile);
            Assert.StartsWith("Già nello slot come ", neri.MotivoNonDisponibile);

            var disponibili = candidati.Membri.Select(c => c.Disponibile).ToList();
            Assert.Equal(disponibili.OrderByDescending(d => d), disponibili);
        }

        [Fact]
        public async Task Chi_lavora_nello_stesso_slot_su_un_altro_sito_non_si_puo_scegliere()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var libero = (await Candidati(contesto, Ruolo.Operaio)).AltriTeam.First(c => c.Disponibile);
            contesto.AssegnazioniTeam.Add(new AssegnazioneTeam
            {
                BarcaId = Barca(contesto, "Barca B"),
                Data = Oggi,
                Slot = Slot.Dalle6Alle12,
                TeamId = contesto.Team.Single(t => t.Nome == "Team 5").Id,
                Persone = { new AssegnazionePersona { DipendenteId = libero.Id, Ruolo = Ruolo.Operaio } }
            });
            contesto.SaveChanges();

            var candidato = Tutti(await Candidati(contesto, Ruolo.Operaio)).Single(c => c.Id == libero.Id);

            Assert.Equal("Occupato Sito 2", candidato.MotivoNonDisponibile);
        }

        [Theory]
        [InlineData(Ruolo.Gruista)]
        [InlineData(Ruolo.Muletista)]
        public async Task La_patente_viene_prima_dei_vincoli_e_in_scadenza_vale_come_valida(Ruolo ruolo)
        {
            using var contesto = ContestoDiTest.ConSeed();

            var candidati = await Candidati(contesto, ruolo);

            foreach (var elenco in new[] { candidati.Membri, candidati.AltriTeam })
            {
                foreach (var sezione in elenco.GroupBy(c => c.Gruppo))
                {
                    var patenti = sezione
                        .Select(c => !c.Patente.Posseduta ? 2 : c.Patente.Stato == StatoPatente.Scaduta ? 1 : 0)
                        .ToList();
                    Assert.Equal(patenti.OrderBy(g => g), patenti);
                }
            }
        }

        [Fact]
        public async Task Per_operaio_viene_prima_chi_non_ha_patenti()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var candidati = await Candidati(contesto, Ruolo.Operaio);

            foreach (var sezione in candidati.AltriTeam.GroupBy(c => c.Gruppo))
            {
                var patentati = sezione.Select(c => c.Patente.Posseduta).ToList();
                Assert.Equal(patentati.OrderBy(p => p), patentati);
            }
        }

        [Fact]
        public async Task A_parita_di_patente_vengono_prima_chi_non_ha_avvisi_e_chi_ha_piu_ore_da_fare()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var candidati = await Candidati(contesto, Ruolo.Operaio);

            foreach (var gruppo in candidati.AltriTeam.Where(c => c.Disponibile).GroupBy(c => (c.Gruppo, c.Patente.Posseduta)))
            {
                var chiavi = gruppo
                    .Select(c => (Avvisi: c.AvvisiForti.Count > 0 ? 2 : c.Avvisi.Count > 0 ? 1 : 0, Ore: -(c.OreMancanti ?? 0)))
                    .ToList();
                Assert.Equal(chiavi.OrderBy(k => k.Avvisi).ThenBy(k => k.Ore), chiavi);
            }
        }

        // Tutto quello che nell'ordine viene prima della preferenza.
        private static (GruppoCandidato, (bool, bool), int, int) ChiaveSenzaPreferenza(CandidatoDTO c) =>
            (c.Gruppo, (c.Patente.Posseduta, c.Patente.Stato == StatoPatente.Scaduta),
                c.AvvisiForti.Count > 0 ? 2 : c.Avvisi.Count > 0 ? 1 : 0, c.OreMancanti ?? 0);

        // Parte da uno slot senza preferenze, così le prove dicono solo quello che aggiungono.
        private static async Task SenzaPreferenze(PortPlannerDbContext contesto)
        {
            contesto.PreferenzeSlot.RemoveRange(contesto.PreferenzeSlot);
            await contesto.SaveChangesAsync();
        }

        private static async Task Preferisce(PortPlannerDbContext contesto, Guid dipendenteId, Slot slot)
        {
            contesto.PreferenzeSlot.Add(new PreferenzaSlot { DipendenteId = dipendenteId, Slot = slot });
            await contesto.SaveChangesAsync();
        }

        [Fact]
        public async Task A_parita_di_tutto_viene_prima_chi_preferisce_lo_slot()
        {
            using var contesto = ContestoDiTest.ConSeed();
            await SenzaPreferenze(contesto);

            // Un gruppo di candidati uguali in tutto tranne il nome: la preferenza passa dall'ultimo al primo posto.
            var gruppo = (await Candidati(contesto, Ruolo.Operaio)).AltriTeam
                .Where(c => c.Disponibile)
                .GroupBy(ChiaveSenzaPreferenza)
                .First(g => g.Count() > 1)
                .ToList();
            var ultimo = gruppo.Last();
            var ordineIniziale = gruppo.Select(c => c.Id).ToList();
            Assert.DoesNotContain(gruppo, c => c.PreferisceSlot);

            await Preferisce(contesto, ultimo.Id, Slot.Dalle6Alle12);
            var dopo = (await Candidati(contesto, Ruolo.Operaio)).AltriTeam;
            var ordinati = dopo.Where(c => ordineIniziale.Contains(c.Id)).Select(c => c.Id).ToList();

            Assert.Equal(ultimo.Id, ordinati.First());
            Assert.True(dopo.Single(c => c.Id == ultimo.Id).PreferisceSlot);
            Assert.Equal(ordineIniziale.Where(id => id != ultimo.Id), ordinati.Skip(1));
        }

        [Fact]
        public async Task Le_ore_mancanti_vengono_prima_della_preferenza()
        {
            using var contesto = ContestoDiTest.ConSeed();
            await SenzaPreferenze(contesto);

            // Due candidati uguali fino agli avvisi, con ore da fare diverse: il primo ne ha di più.
            var coppia = (await Candidati(contesto, Ruolo.Operaio)).AltriTeam
                .Where(c => c.Disponibile && c.OreMancanti != null)
                .GroupBy(c => (c.Gruppo, (c.Patente.Posseduta, c.Patente.Stato == StatoPatente.Scaduta), c.AvvisiForti.Count > 0 ? 2 : c.Avvisi.Count > 0 ? 1 : 0))
                .Select(g => g.OrderBy(c => c.OreMancanti).ToList())
                .First(g => g.First().OreMancanti != g.Last().OreMancanti);
            var meno = coppia.First();
            var piu = coppia.Last();

            await Preferisce(contesto, meno.Id, Slot.Dalle6Alle12);
            var ordine = (await Candidati(contesto, Ruolo.Operaio)).AltriTeam.Select(c => c.Id).ToList();

            Assert.True(ordine.IndexOf(piu.Id) < ordine.IndexOf(meno.Id));
        }

        [Fact]
        public async Task Conta_solo_la_preferenza_dello_slot_cercato_e_vale_anche_per_i_chiamati()
        {
            using var contesto = ContestoDiTest.ConSeed();
            await SenzaPreferenze(contesto);
            var chiamato = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Marini").Id;
            var pini = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Pini").Id;
            await Preferisce(contesto, chiamato, Slot.Dalle6Alle12);
            await Preferisce(contesto, pini, Slot.Dalle18Alle24);

            var candidati = Tutti(await Candidati(contesto, Ruolo.Operaio)).ToList();

            Assert.True(candidati.Single(c => c.Id == chiamato).PreferisceSlot);
            Assert.False(candidati.Single(c => c.Id == pini).PreferisceSlot);
            Assert.Single(candidati, c => c.PreferisceSlot);
        }

        [Fact]
        public async Task Chi_e_bloccato_non_mostra_la_preferenza()
        {
            using var contesto = ContestoDiTest.ConSeed();
            await SenzaPreferenze(contesto);
            var gia = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Fontana").Id;
            await Preferisce(contesto, gia, Slot.Dalle6Alle12);

            var fontana = Tutti(await Candidati(contesto, Ruolo.Operaio)).Single(c => c.Id == gia);

            Assert.False(fontana.Disponibile);
            Assert.False(fontana.PreferisceSlot);
        }

        [Fact]
        public async Task Gli_avvisi_contrattuali_arrivano_dalla_validazione_e_le_ore_solo_a_chi_ha_il_contratto()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var candidati = Tutti(await Candidati(contesto, Ruolo.Operaio, Slot.Dalle0Alle6)).ToList();

            Assert.Null(candidati.Single(c => c.Nome == "Luigi Marini").OreMancanti);

            var conti = candidati.Single(c => c.Nome == "Anna Conti");
            Assert.NotNull(conti.OreMancanti);
            Assert.Contains(conti.Avvisi, a => a.Contains("12 h"));
        }

        [Theory]
        [InlineData(1, false)]
        [InlineData(2, true)]
        [InlineData(4, true)]
        [InlineData(5, false)]
        public async Task Le_assenze_del_giorno_comprendono_gli_estremi(int daOggi, bool assente)
        {
            using var contesto = ContestoDiTest.ConSeed();
            var conti = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Conti").Id;

            var assenze = await new AssenzeService(contesto).Query(new AssenzeDelGiornoQuery { Data = Oggi.AddDays(daOggi) });

            Assert.Equal(assente, assenze.Any(a => a.DipendenteId == conti));
        }

        [Fact]
        public async Task Le_assenze_non_approvate_non_contano_e_la_malattia_prevale()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var fontana = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Fontana").Id;
            var conti = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Conti").Id;
            contesto.Assenze.Add(new Assenza
            {
                DipendenteId = conti, Tipo = TipoAssenza.Malattia, Stato = StatoAssenza.Approvata,
                Dal = Oggi.AddDays(3), Al = Oggi.AddDays(3)
            });
            contesto.SaveChanges();
            var servizio = new AssenzeService(contesto);

            // Il permesso di Sara Fontana, nel seed, è ancora in attesa.
            var inAttesa = await servizio.Query(new AssenzeDelGiornoQuery { Data = Oggi.AddDays(6) });
            var doppia = await servizio.Query(new AssenzeDelGiornoQuery { Data = Oggi.AddDays(3) });

            Assert.DoesNotContain(inAttesa, a => a.DipendenteId == fontana);
            Assert.Equal(TipoAssenza.Malattia, doppia.Single(a => a.DipendenteId == conti).Tipo);
        }

        [Fact]
        public async Task A_parita_di_tipo_vince_l_assenza_che_finisce_piu_tardi_nel_giorno_e_nel_periodo()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var monti = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Monti").Id;
            var vitale = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Vitale").Id;
            var primo = Oggi.AddDays(40);
            // Monti: ferie corte e permesso lungo, nell'ordine in cui il database le restituisce.
            // Vitale: ferie lunghe sovrapposte a una malattia che finisce prima, poi una seconda malattia più lunga.
            contesto.Assenze.AddRange(
                new Assenza { DipendenteId = monti, Tipo = TipoAssenza.Ferie, Stato = StatoAssenza.Approvata, Dal = primo, Al = primo.AddDays(1) },
                new Assenza { DipendenteId = monti, Tipo = TipoAssenza.Permesso, Stato = StatoAssenza.Approvata, Dal = primo, Al = primo.AddDays(5) },
                new Assenza { DipendenteId = vitale, Tipo = TipoAssenza.Ferie, Stato = StatoAssenza.Approvata, Dal = primo, Al = primo.AddDays(9) },
                new Assenza { DipendenteId = vitale, Tipo = TipoAssenza.Malattia, Stato = StatoAssenza.Approvata, Dal = primo, Al = primo.AddDays(1) },
                new Assenza { DipendenteId = vitale, Tipo = TipoAssenza.Malattia, Stato = StatoAssenza.Approvata, Dal = primo, Al = primo.AddDays(3) });
            contesto.SaveChanges();
            var servizio = new AssenzeService(contesto);

            var delGiorno = await servizio.Query(new AssenzeDelGiornoQuery { Data = primo });
            var delPeriodo = (await servizio.Query(new AssenzeDelPeriodoQuery { Dal = primo, Al = primo.AddDays(1) }))[primo.AddDays(1)];

            foreach (var scelte in new[] { delGiorno, delPeriodo })
            {
                var dueMonti = scelte.Single(a => a.DipendenteId == monti);
                Assert.Equal(TipoAssenza.Permesso, dueMonti.Tipo);
                Assert.Equal(primo.AddDays(5), dueMonti.Al);
                var dueVitale = scelte.Single(a => a.DipendenteId == vitale);
                Assert.Equal(TipoAssenza.Malattia, dueVitale.Tipo);
                Assert.Equal(primo.AddDays(3), dueVitale.Al);
            }
        }

        [Theory]
        [InlineData("2026-11-18", "2026-11-18", "18 nov")]
        [InlineData("2026-11-18", "2026-11-20", "18 – 20 nov")]
        [InlineData("2026-11-29", "2026-12-02", "29 nov – 2 dic")]
        public void Il_periodo_di_assenza_si_legge_in_breve(string dal, string al, string atteso)
        {
            var assenza = new AssenzaDelGiornoDTO { Dal = DateOnly.Parse(dal), Al = DateOnly.Parse(al) };

            Assert.Equal(atteso, assenza.Periodo);
        }

        [Fact]
        public async Task Il_capogruppo_assente_si_vede_anche_se_non_e_nel_turno()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var pagina = await Pagina(contesto, Slot.Dalle12Alle18, daOggi: 2);

            Assert.Equal("Anna Conti", pagina.CapogruppoNome);
            Assert.Equal(TipoAssenza.Ferie, pagina.AssenzaCapogruppo.Tipo);
            Assert.DoesNotContain(pagina.Sezioni.SelectMany(s => s.Persone), p => p.Nome == "Anna Conti");
        }

        [Fact]
        public async Task Chi_e_nel_turno_ed_e_assente_lascia_il_turno_scoperto()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var neri = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Neri").Id;
            contesto.Assenze.Add(new Assenza
            {
                DipendenteId = neri, Tipo = TipoAssenza.Malattia, Stato = StatoAssenza.Approvata, Dal = Oggi, Al = Oggi
            });
            contesto.SaveChanges();

            var persone = (await Pagina(contesto, Slot.Dalle6Alle12)).Sezioni.SelectMany(s => s.Persone).ToList();

            Assert.Equal(TipoAssenza.Malattia, persone.Single(p => p.Id == neri).Assenza.Tipo);
            Assert.All(persone.Where(p => p.Id != neri), p => Assert.Null(p.Assenza));
        }

        [Fact]
        public async Task Chi_e_assente_si_puo_scegliere_ma_va_dopo_gli_altri_e_prima_dei_bloccati()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var candidati = await Servizio(contesto).Query(new CandidatiSlotQuery
            {
                BarcaId = Barca(contesto, "Barca A"),
                Data = Oggi.AddDays(2),
                Slot = Slot.Dalle12Alle18,
                Ruolo = Ruolo.Gruista,
                Istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle0Alle6).AddHours(-1)
            });

            var conti = candidati.Membri.Single(c => c.Nome == "Anna Conti");
            Assert.True(conti.Disponibile);
            Assert.NotNull(conti.Assenza);
            Assert.Equal(GruppoCandidato.Assente, conti.Gruppo);
            Assert.Equal(candidati.Membri.Select(c => c.Gruppo).OrderBy(g => g), candidati.Membri.Select(c => c.Gruppo));
        }

        [Theory]
        [InlineData(false, false, "Assegnato come gruista senza competenza né patente gru")]
        [InlineData(true, false, "Assegnato come gruista senza patente gru")]
        [InlineData(false, true, "Il ruolo di gruista non è tra le sue competenze")]
        [InlineData(true, true, null)]
        public void L_anomalia_di_assegnazione_e_una_sola(bool competenza, bool patente, string attesa)
        {
            var dipendente = new Dipendente { RuoloPrincipale = competenza ? Ruolo.Gruista : Ruolo.Operaio };
            if (patente)
                dipendente.Patenti.Add(new Patente { Tipo = TipoPatente.Gru, Scadenza = Oggi.AddYears(1) });

            Assert.Equal(attesa, dipendente.AnomaliaDiAssegnazione(Ruolo.Gruista));
        }

        [Fact]
        public async Task Senza_un_team_nello_slot_non_ci_sono_candidati()
        {
            using var contesto = ContestoDiTest.ConSeed();

            Assert.Null(await Candidati(contesto, Ruolo.Operaio, Slot.Dalle12Alle18));
        }
    }
}
