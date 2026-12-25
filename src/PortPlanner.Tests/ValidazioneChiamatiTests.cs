using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Disponibilita;

namespace PortPlanner.Tests
{
    // Le regole dei chiamati (un turno al giorno, disponibilità), il preavviso per tutti e gli avvisi forti (assenze e contratto).
    // Gli avvisi non bloccano mai: qui si controlla solo cosa viene segnalato e con quale gravità.
    public class ValidazioneChiamatiTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly DateOnly Giorno = new(2026, 11, 25);

        private static ISet<DateOnly> Disponibile(params DateOnly[] giorni) => giorni.ToHashSet();

        private static Guid IdDi(PortPlannerDbContext contesto, string cognome) =>
            contesto.Dipendenti.Single(d => d.Utente.Cognome == cognome).Id;

        // L'istante in cui si assegna, tante ore prima dell'inizio dello slot (negativo: a slot già iniziato).
        private static DateTimeOffset Istante(DateOnly data, Slot slot, int oreDiAnticipo) =>
            RichiesteTempo.InizioSlot(data, slot).AddHours(-oreDiAnticipo);

        // --- Regole senza database ---

        [Fact]
        public void Un_solo_turno_nel_giorno_con_disponibilita_dichiarata_non_da_avvisi()
        {
            var avvisi = RegoleContrattuali.ValutaChiamato(new[] { (Giorno, Slot.Dalle6Alle12) }, Giorno, Slot.Dalle6Alle12,
                Disponibile(Giorno));

            Assert.Empty(avvisi);
        }

        [Fact]
        public void Un_secondo_turno_nello_stesso_giorno_e_un_avviso_normale()
        {
            var avvisi = RegoleContrattuali.ValutaChiamato(new[] { (Giorno, Slot.Dalle0Alle6) }, Giorno, Slot.Dalle18Alle24,
                Disponibile(Giorno));

            var avviso = Assert.Single(avvisi);
            Assert.Equal(TipoAvviso.UnTurnoAlGiorno, avviso.Tipo);
            Assert.Equal(GravitaAvviso.Normale, avviso.Gravita);
            Assert.Contains("0–6", avviso.Testo);
        }

        [Fact]
        public void Un_turno_in_un_altro_giorno_non_conta_come_secondo_turno()
        {
            var avvisi = RegoleContrattuali.ValutaChiamato(new[] { (Giorno.AddDays(1), Slot.Dalle6Alle12) }, Giorno,
                Slot.Dalle6Alle12, Disponibile(Giorno));

            Assert.Empty(avvisi);
        }

        [Fact]
        public void Il_turno_stesso_tra_quelli_esistenti_non_e_un_secondo_turno()
        {
            var avvisi = RegoleContrattuali.ValutaChiamato(new[] { (Giorno, Slot.Dalle6Alle12) }, Giorno, Slot.Dalle6Alle12,
                Disponibile(Giorno));

            Assert.DoesNotContain(avvisi, a => a.Tipo == TipoAvviso.UnTurnoAlGiorno);
        }

        [Fact]
        public void Senza_giorni_dichiarati_la_disponibilita_manca()
        {
            var avvisi = RegoleContrattuali.ValutaChiamato(Array.Empty<(DateOnly, Slot)>(), Giorno, Slot.Dalle6Alle12,
                Disponibile());

            Assert.Equal(TipoAvviso.DisponibilitaNonDichiarata, Assert.Single(avvisi).Tipo);
        }

        [Fact]
        public void Un_altro_giorno_dichiarato_non_copre_il_giorno_del_turno()
        {
            var avvisi = RegoleContrattuali.ValutaChiamato(Array.Empty<(DateOnly, Slot)>(), Giorno, Slot.Dalle6Alle12,
                Disponibile(Giorno.AddDays(1)));

            Assert.Equal(TipoAvviso.DisponibilitaNonDichiarata, Assert.Single(avvisi).Tipo);
        }

        [Theory]
        [InlineData(23, true)]
        [InlineData(1, true)]
        [InlineData(-2, true)]
        [InlineData(24, false)]
        [InlineData(48, false)]
        public void Il_preavviso_e_breve_sotto_le_24_ore(int oreDiAnticipo, bool breve)
        {
            var avviso = RegoleContrattuali.ValutaPreavviso(Giorno, Slot.Dalle12Alle18, Istante(Giorno, Slot.Dalle12Alle18, oreDiAnticipo));

            Assert.Equal(breve, avviso != null);
            if (breve)
                Assert.Equal(GravitaAvviso.Normale, avviso.Gravita);
        }

        [Fact]
        public void Il_contratto_scaduto_e_un_avviso_forte_ma_il_giorno_di_fine_vale_ancora()
        {
            var validita = new ValiditaPersona
            {
                Inizio = Giorno.AddYears(-1),
                Fine = Giorno,
                Assenze = new List<Services.Assenze.AssenzaDelGiornoDTO>()
            };

            Assert.Empty(RegoleContrattuali.ValutaValidita(validita, Giorno, turnoAssegnato: false));

            var avviso = Assert.Single(RegoleContrattuali.ValutaValidita(validita, Giorno.AddDays(1), turnoAssegnato: false));
            Assert.Equal(TipoAvviso.ContrattoNonValido, avviso.Tipo);
            Assert.Equal(GravitaAvviso.Forte, avviso.Gravita);
            Assert.Equal("Contratto scaduto il 25/11", avviso.Testo);
        }

        [Fact]
        public void Il_contratto_non_ancora_iniziato_e_un_avviso_forte()
        {
            var validita = new ValiditaPersona
            {
                Inizio = Giorno,
                Assenze = new List<Services.Assenze.AssenzaDelGiornoDTO>()
            };

            var avviso = Assert.Single(RegoleContrattuali.ValutaValidita(validita, Giorno.AddDays(-1), turnoAssegnato: false));
            Assert.Equal(TipoAvviso.ContrattoNonValido, avviso.Tipo);
            Assert.Equal(GravitaAvviso.Forte, avviso.Gravita);
            Assert.Equal("Contratto non ancora iniziato: parte il 25/11", avviso.Testo);
        }

        [Fact]
        public void L_assenza_e_un_avviso_forte_e_dice_che_il_turno_e_scoperto_solo_se_la_persona_c_e_gia()
        {
            var assenze = new List<Services.Assenze.AssenzaDelGiornoDTO>
            {
                new() { Tipo = TipoAssenza.Ferie, Dal = Giorno, Al = Giorno.AddDays(4) }
            };
            var validita = new ValiditaPersona { Inizio = Giorno.AddYears(-1), Assenze = assenze };

            var candidato = Assert.Single(RegoleContrattuali.ValutaValidita(validita, Giorno, turnoAssegnato: false));
            var assegnato = Assert.Single(RegoleContrattuali.ValutaValidita(validita, Giorno, turnoAssegnato: true));

            Assert.Equal(TipoAvviso.Assenza, candidato.Tipo);
            Assert.Equal(GravitaAvviso.Forte, candidato.Gravita);
            Assert.StartsWith("In ferie", candidato.Testo);
            Assert.DoesNotContain("turno scoperto", candidato.Testo);
            Assert.EndsWith(" · turno scoperto", assegnato.Testo);
            Assert.Empty(RegoleContrattuali.ValutaValidita(validita, Giorno.AddDays(5), turnoAssegnato: true));
        }

        [Fact]
        public void Con_due_assenze_nello_stesso_giorno_vince_la_malattia()
        {
            var assenze = new List<Services.Assenze.AssenzaDelGiornoDTO>
            {
                new() { Tipo = TipoAssenza.Ferie, Dal = Giorno, Al = Giorno.AddDays(9) },
                new() { Tipo = TipoAssenza.Malattia, Dal = Giorno, Al = Giorno }
            };
            var validita = new ValiditaPersona { Inizio = Giorno.AddYears(-1), Assenze = assenze };

            Assert.StartsWith("In malattia", Assert.Single(RegoleContrattuali.ValutaValidita(validita, Giorno, turnoAssegnato: false)).Testo);
        }

        [Fact]
        public void Il_primo_giorno_di_contratto_non_da_avvisi()
        {
            var validita = new ValiditaPersona
            {
                Inizio = Giorno,
                Assenze = new List<Services.Assenze.AssenzaDelGiornoDTO>()
            };

            Assert.Empty(RegoleContrattuali.ValutaValidita(validita, Giorno, turnoAssegnato: false));
        }

        [Fact]
        public void Senza_data_di_fine_il_contratto_non_scade_mai()
        {
            var validita = new ValiditaPersona
            {
                Inizio = Giorno.AddYears(-1),
                Assenze = new List<Services.Assenze.AssenzaDelGiornoDTO>()
            };

            Assert.Empty(RegoleContrattuali.ValutaValidita(validita, Giorno.AddYears(50), turnoAssegnato: false));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void A_parita_di_tipo_vince_l_assenza_che_finisce_piu_tardi(bool invertiOrdine)
        {
            var assenze = new List<Services.Assenze.AssenzaDelGiornoDTO>
            {
                new() { Tipo = TipoAssenza.Ferie, Dal = Giorno, Al = Giorno.AddDays(2) },
                new() { Tipo = TipoAssenza.Permesso, Dal = Giorno.AddDays(-3), Al = Giorno.AddDays(9) }
            };
            if (invertiOrdine)
                assenze.Reverse();
            var validita = new ValiditaPersona { Inizio = Giorno.AddYears(-1), Assenze = assenze };

            var testo = Assert.Single(RegoleContrattuali.ValutaValidita(validita, Giorno, turnoAssegnato: false)).Testo;

            Assert.Equal($"In permesso {assenze.Single(a => a.Tipo == TipoAssenza.Permesso).Periodo}", testo);
        }

        [Fact]
        public void Con_due_malattie_vince_quella_che_finisce_piu_tardi()
        {
            var assenze = new List<Services.Assenze.AssenzaDelGiornoDTO>
            {
                new() { Tipo = TipoAssenza.Malattia, Dal = Giorno, Al = Giorno.AddDays(1) },
                new() { Tipo = TipoAssenza.Malattia, Dal = Giorno, Al = Giorno.AddDays(6) }
            };
            var validita = new ValiditaPersona { Inizio = Giorno.AddYears(-1), Assenze = assenze };

            var testo = Assert.Single(RegoleContrattuali.ValutaValidita(validita, Giorno, turnoAssegnato: false)).Testo;

            Assert.Equal($"In malattia {assenze[1].Periodo}", testo);
        }

        [Fact]
        public void L_ultimo_giorno_di_assenza_da_ancora_l_avviso_con_il_testo_esatto()
        {
            var assenze = new List<Services.Assenze.AssenzaDelGiornoDTO>
            {
                new() { Tipo = TipoAssenza.Ferie, Dal = Giorno.AddDays(-4), Al = Giorno }
            };
            var validita = new ValiditaPersona { Inizio = Giorno.AddYears(-1), Assenze = assenze };

            Assert.Equal("In ferie 21 – 25 nov", Assert.Single(RegoleContrattuali.ValutaValidita(validita, Giorno, turnoAssegnato: false)).Testo);
            Assert.Equal("In ferie 21 – 25 nov · turno scoperto", Assert.Single(RegoleContrattuali.ValutaValidita(validita, Giorno, turnoAssegnato: true)).Testo);
        }

        // --- Il servizio, sul seed ---

        [Fact]
        public async Task Luigi_Marini_a_chiamata_senza_disponibilita_ha_solo_quell_avviso()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var data = Oggi.AddDays(40);

            var risposta = await ServiziDiTest.Validazione(contesto).Query(new ValutaTurnoQuery
            {
                DipendenteId = IdDi(contesto, "Marini"),
                Data = data,
                Slot = Slot.Dalle12Alle18,
                Istante = Istante(data, Slot.Dalle12Alle18, 72)
            });

            Assert.Equal(TipoAvviso.DisponibilitaNonDichiarata, Assert.Single(risposta.Avvisi).Tipo);
            Assert.Empty(risposta.AvvisiForti);
        }

        [Fact]
        public async Task Luigi_Marini_con_la_disponibilita_dichiarata_e_senza_altri_turni_non_ha_avvisi()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var data = Oggi.AddDays(40);
            var luigi = IdDi(contesto, "Marini");
            contesto.DisponibilitaGiorni.Add(new DisponibilitaGiorno { DipendenteId = luigi, Data = data, Disponibile = true });
            await contesto.SaveChangesAsync();

            var risposta = await ServiziDiTest.Validazione(contesto).Query(new ValutaTurnoQuery
            {
                DipendenteId = luigi,
                Data = data,
                Slot = Slot.Dalle12Alle18,
                Istante = Istante(data, Slot.Dalle12Alle18, 72)
            });

            Assert.Empty(risposta.Avvisi);
        }

        [Fact]
        public async Task Una_disponibilita_spenta_vale_come_non_dichiarata()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var data = Oggi.AddDays(40);
            var luigi = IdDi(contesto, "Marini");
            contesto.DisponibilitaGiorni.Add(new DisponibilitaGiorno { DipendenteId = luigi, Data = data, Disponibile = false });
            await contesto.SaveChangesAsync();

            var risposta = await ServiziDiTest.Validazione(contesto).Query(new ValutaTurnoQuery
            {
                DipendenteId = luigi,
                Data = data,
                Slot = Slot.Dalle12Alle18,
                Istante = Istante(data, Slot.Dalle12Alle18, 72)
            });

            Assert.Equal(TipoAvviso.DisponibilitaNonDichiarata, Assert.Single(risposta.Avvisi).Tipo);
        }

        [Fact]
        public async Task Assegnare_un_chiamato_con_meno_di_24_ore_di_preavviso_e_un_avviso()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var data = Oggi.AddDays(40);
            var luigi = IdDi(contesto, "Marini");
            contesto.DisponibilitaGiorni.Add(new DisponibilitaGiorno { DipendenteId = luigi, Data = data, Disponibile = true });
            await contesto.SaveChangesAsync();

            var risposta = await ServiziDiTest.Validazione(contesto).Query(new ValutaTurnoQuery
            {
                DipendenteId = luigi,
                Data = data,
                Slot = Slot.Dalle12Alle18,
                Istante = Istante(data, Slot.Dalle12Alle18, 10)
            });

            Assert.Equal(TipoAvviso.PreavvisoBreve, Assert.Single(risposta.Avvisi).Tipo);
        }

        [Fact]
        public async Task Chi_e_a_contratto_non_ha_le_regole_dei_chiamati()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var data = Oggi.AddDays(40);

            // A Marco Bruno si applica il preavviso, anche senza una dichiarazione di disponibilità.
            var risposta = await ServiziDiTest.Validazione(contesto).Query(new ValutaTurnoQuery
            {
                DipendenteId = IdDi(contesto, "Bruno"),
                Data = data,
                Slot = Slot.Dalle12Alle18,
                Istante = Istante(data, Slot.Dalle12Alle18, 10)
            });

            Assert.DoesNotContain(risposta.Avvisi, a => a.Tipo is TipoAvviso.DisponibilitaNonDichiarata
                or TipoAvviso.UnTurnoAlGiorno);
            var avviso = Assert.Single(risposta.Avvisi);
            Assert.Equal(TipoAvviso.PreavvisoBreve, avviso.Tipo);
            Assert.Equal(GravitaAvviso.Normale, avviso.Gravita);
        }

        [Theory]
        [InlineData(null, false)]
        [InlineData(25, false)]
        [InlineData(24, false)]
        [InlineData(23, true)]
        [InlineData(-1, true)]
        public void Il_badge_dipende_dalla_data_originale_e_scade_a_fine_turno(int? anticipo, bool breve)
        {
            const Slot slot = Slot.Dalle12Alle18;
            DateTimeOffset? assegnato = anticipo.HasValue ? Istante(Giorno, slot, anticipo.Value) : null;
            var fine = RichiesteTempo.FineSlot(Giorno, slot);
            Assert.Equal(breve, RegoleContrattuali.MostraPreavvisoBreve(Giorno, slot, assegnato, fine.AddTicks(-1)));
            Assert.False(RegoleContrattuali.MostraPreavvisoBreve(Giorno, slot, assegnato, fine));
        }

        [Theory]
        [InlineData("Pellegrini", "Contratto scaduto")]
        [InlineData("Basile", "Contratto non ancora iniziato")]
        public async Task Contratto_scaduto_e_non_iniziato_sono_avvisi_forti_e_non_normali(string cognome, string inizio)
        {
            using var contesto = ContestoDiTest.ConSeed();
            var data = Oggi;

            var risposta = await ServiziDiTest.Validazione(contesto).Query(new ValutaTurnoQuery
            {
                DipendenteId = IdDi(contesto, cognome),
                Data = data,
                Slot = Slot.Dalle6Alle12,
                Istante = Istante(data, Slot.Dalle6Alle12, 72)
            });

            var forte = Assert.Single(risposta.AvvisiForti);
            Assert.Equal(TipoAvviso.ContrattoNonValido, forte.Tipo);
            Assert.StartsWith(inizio, forte.Testo);
            Assert.DoesNotContain(risposta.Avvisi, a => a.Gravita == GravitaAvviso.Forte);
        }

        [Fact]
        public async Task Chi_e_in_ferie_ha_un_avviso_forte_ma_il_turno_si_puo_valutare()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var data = Oggi.AddDays(40);
            var bruno = IdDi(contesto, "Bruno");
            contesto.Assenze.Add(new Assenza
            {
                DipendenteId = bruno, Tipo = TipoAssenza.Ferie, Stato = StatoAssenza.Approvata, Dal = data, Al = data.AddDays(2)
            });
            await contesto.SaveChangesAsync();

            var risposta = await ServiziDiTest.Validazione(contesto).Query(new ValutaTurnoQuery
            {
                DipendenteId = bruno,
                Data = data,
                Slot = Slot.Dalle12Alle18,
                Istante = Istante(data, Slot.Dalle12Alle18, 72)
            });

            var forte = Assert.Single(risposta.AvvisiForti);
            Assert.Equal(TipoAvviso.Assenza, forte.Tipo);
            Assert.DoesNotContain("turno scoperto", forte.Testo);
        }

        [Fact]
        public async Task Un_turno_assegnato_a_chi_e_in_malattia_e_scoperto_e_l_avviso_e_forte()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var turno = contesto.AssegnazioniPersone
                .Where(p => p.AssegnazioneTeam.Data >= Oggi && p.NonSvolto == false)
                .Select(p => new { p.DipendenteId, p.AssegnazioneTeam.Data, p.AssegnazioneTeam.Slot })
                .OrderBy(p => p.Data).First();
            contesto.Assenze.Add(new Assenza
            {
                DipendenteId = turno.DipendenteId, Tipo = TipoAssenza.Malattia, Stato = StatoAssenza.Approvata,
                Dal = turno.Data, Al = turno.Data
            });
            await contesto.SaveChangesAsync();

            var avvisi = await ServiziDiTest.Validazione(contesto).Query(new AvvisiTurniQuery { Dal = turno.Data, Al = turno.Data });

            var persona = avvisi.Single(a => a.DipendenteId == turno.DipendenteId && a.Slot == turno.Slot);
            var assenza = persona.Avvisi.Single(a => a.Tipo == TipoAvviso.Assenza);
            Assert.Equal(GravitaAvviso.Forte, assenza.Gravita);
            Assert.EndsWith(" · turno scoperto", assenza.Testo);
        }

        [Fact]
        public async Task Un_assente_non_approvato_non_produce_avvisi()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var data = Oggi.AddDays(40);
            var bruno = IdDi(contesto, "Bruno");
            contesto.Assenze.Add(new Assenza
            {
                DipendenteId = bruno, Tipo = TipoAssenza.Ferie, Stato = StatoAssenza.InAttesa, Dal = data, Al = data
            });
            await contesto.SaveChangesAsync();

            var risposta = await ServiziDiTest.Validazione(contesto).Query(new ValutaTurnoQuery
            {
                DipendenteId = bruno,
                Data = data,
                Slot = Slot.Dalle12Alle18,
                Istante = Istante(data, Slot.Dalle12Alle18, 72)
            });

            Assert.Empty(risposta.AvvisiForti);
        }
    }
}
