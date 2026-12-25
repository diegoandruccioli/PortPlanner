using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;

namespace PortPlanner.Tests
{
    // Ore settimanali, straordinari, riposo settimanale e lavoro notturno, tutto con date fisse.
    public class ValidazioneOreTests
    {
        private static readonly DateOnly Lunedi = new(2026, 11, 16);
        private static readonly DateTimeOffset IstanteDiProva = new(2026, 11, 16, 0, 0, 0, TimeSpan.Zero);
        private static readonly DatiContratto A36 = new DatiContratto
        {
            Tipo = TipoContratto.AContratto,
            OreSettimanali = 36
        };
        private static readonly DatiContratto A38 = new DatiContratto
        {
            Tipo = TipoContratto.AContratto,
            OreSettimanali = 38
        };
        private static readonly DatiContratto Chiamata = new DatiContratto { Tipo = TipoContratto.AChiamata };

        // Un turno in ognuno dei giorni indicati, contati da lunedì.
        private static List<(DateOnly Data, Slot Slot)> Turni(Slot slot, params int[] giorni) =>
            giorni.Select(g => (Lunedi.AddDays(g), slot)).ToList();

        private static List<TipoAvviso> Tipi(DatiContratto contratto, List<(DateOnly Data, Slot Slot)> turni, int giorno, Slot slot) =>
            RegoleContrattuali.ValutaOreERiposi(contratto, turni, Lunedi.AddDays(giorno), slot).Select(a => a.Tipo).ToList();

        // --- Ore settimanali e straordinari ---

        [Fact]
        public void La_settimana_va_da_lunedi_a_domenica()
        {
            Assert.Equal(Lunedi, Lunedi.InizioSettimana());
            Assert.Equal(Lunedi, Lunedi.AddDays(6).InizioSettimana());
            Assert.Equal(Lunedi.AddDays(7), Lunedi.AddDays(7).InizioSettimana());
        }

        [Fact]
        public void Con_36_ore_il_sesto_turno_va_bene_e_il_settimo_no()
        {
            var cinque = Turni(Slot.Dalle6Alle12, 0, 1, 2, 3, 4);
            Assert.DoesNotContain(TipoAvviso.OreSettimanali, Tipi(A36, cinque, 5, Slot.Dalle6Alle12));

            var sei = Turni(Slot.Dalle6Alle12, 0, 1, 2, 3, 4, 5);
            Assert.Contains(TipoAvviso.OreSettimanali, Tipi(A36, sei, 4, Slot.Dalle12Alle18));
        }

        [Fact]
        public void Con_38_ore_il_settimo_turno_produce_4_ore_di_straordinario()
        {
            var sette = Turni(Slot.Dalle6Alle12, 0, 1, 2, 3, 4, 5, 6);

            var straordinario = Assert.Single(RegoleContrattuali.Straordinari(sette, 38));
            Assert.Equal((Lunedi.AddDays(6), 4), straordinario);
        }

        [Fact]
        public void In_una_settimana_a_cavallo_d_anno_lo_straordinario_conta_nell_anno_del_turno()
        {
            // Settimana 28/12/2026 - 03/01/2027: sei turni nel 2026, poi due nel 2027 che superano le 36 ore.
            var turni = new List<(DateOnly Data, Slot Slot)>();
            for (var giorno = 28; giorno <= 31; giorno++)
                turni.Add((new DateOnly(2026, 12, giorno), Slot.Dalle6Alle12));
            turni.Add((new DateOnly(2026, 12, 30), Slot.Dalle12Alle18));
            turni.Add((new DateOnly(2026, 12, 31), Slot.Dalle12Alle18));
            turni.Add((new DateOnly(2027, 1, 1), Slot.Dalle6Alle12));
            turni.Add((new DateOnly(2027, 1, 2), Slot.Dalle6Alle12));

            Assert.Equal(0, RegoleContrattuali.StraordinariNellAnno(A36, turni, 2026));
            Assert.Equal(12, RegoleContrattuali.StraordinariNellAnno(A36, turni, 2027));
        }

        [Fact]
        public void Il_saldo_iniziale_conta_solo_nel_suo_anno()
        {
            var contratto = new DatiContratto
            {
                Tipo = TipoContratto.AContratto,
                OreSettimanali = 36,
                StraordinariPregressi = 52,
                AnnoStraordinariPregressi = 2026
            };

            Assert.Equal(52, RegoleContrattuali.StraordinariNellAnno(contratto, Turni(Slot.Dalle6Alle12, 0), 2026));
            Assert.Equal(0, RegoleContrattuali.StraordinariNellAnno(contratto, Turni(Slot.Dalle6Alle12, 0), 2027));
        }

        [Fact]
        public void Senza_data_del_cambio_i_straordinari_restano_identici()
        {
            var turni = Turni(Slot.Dalle6Alle12, 0, 1, 2, 3, 4, 5, 6);
            var contratto = new DatiContratto { Tipo = TipoContratto.AContratto, OreSettimanali = 36 };

            Assert.Equal(RegoleContrattuali.Straordinari(turni, 36).Sum(s => s.Ore),
                RegoleContrattuali.StraordinariNellAnno(contratto, turni, 2026));
        }

        [Fact]
        public void Con_data_del_cambio_i_turni_precedenti_non_contano()
        {
            var prima = Lunedi.AddDays(-7);
            var turni = new List<(DateOnly Data, Slot Slot)>
            {
                (prima, Slot.Dalle6Alle12),
                (Lunedi, Slot.Dalle6Alle12),
                (Lunedi.AddDays(1), Slot.Dalle6Alle12),
                (Lunedi.AddDays(2), Slot.Dalle6Alle12),
                (Lunedi.AddDays(3), Slot.Dalle6Alle12),
                (Lunedi.AddDays(4), Slot.Dalle6Alle12),
                (Lunedi.AddDays(5), Slot.Dalle6Alle12),
                (Lunedi.AddDays(6), Slot.Dalle6Alle12)
            };
            var contratto = new DatiContratto
            {
                Tipo = TipoContratto.AContratto,
                OreSettimanali = 36,
                DataCambioContratto = Lunedi
            };

            Assert.Equal(6, RegoleContrattuali.StraordinariNellAnno(contratto, turni, 2026));
        }

        [Theory]
        [InlineData(36, 300)]
        [InlineData(38, 250)]
        public void Il_limite_degli_straordinari_dipende_dalle_ore_settimanali(int ore, int limite)
        {
            Assert.Equal(limite, RegoleContrattuali.LimiteStraordinari(ore));
        }

        [Fact]
        public void Oltre_il_limite_annuo_arriva_anche_l_avviso_sugli_straordinari()
        {
            var contratto = new DatiContratto
            {
                Tipo = TipoContratto.AContratto,
                OreSettimanali = 38,
                StraordinariPregressi = 250,
                AnnoStraordinariPregressi = 2026
            };
            var sei = Turni(Slot.Dalle6Alle12, 0, 1, 2, 3, 4, 5);

            Assert.Contains(TipoAvviso.StraordinariAnnui, Tipi(contratto, sei, 6, Slot.Dalle6Alle12));
        }

        // --- Riposo settimanale ---

        [Fact]
        public void Dal_lunedi_al_venerdi_con_il_fine_settimana_libero_non_ci_sono_avvisi()
        {
            var turni = Turni(Slot.Dalle6Alle12, 0, 1, 2, 3, 4, 7, 8, 9, 10, 11, 14, 15, 16, 17, 18, 21, 22, 23, 24, 25);

            for (var giorno = 7; giorno <= 18; giorno++)
                Assert.DoesNotContain(TipoAvviso.RiposoSettimanale, Tipi(A38, turni, giorno, Slot.Dalle6Alle12));
        }

        [Fact]
        public void Il_riposo_vale_in_qualunque_giorno_anche_lavorando_il_sabato_e_la_domenica()
        {
            // Al porto si lavora tutti i giorni: qui i giorni liberi sono martedì e mercoledì.
            var giorni = Enumerable.Range(-14, 42).Where(g => ((g % 7) + 7) % 7 is not (1 or 2)).ToArray();
            var turni = Turni(Slot.Dalle6Alle12, giorni);

            foreach (var giorno in giorni.Where(g => g >= 0 && g <= 13))
                Assert.DoesNotContain(TipoAvviso.RiposoSettimanale, Tipi(A38, turni, giorno, Slot.Dalle6Alle12));
        }

        [Fact]
        public void Un_solo_riposo_in_14_giorni_da_avviso()
        {
            // Trenta giorni di turni con due soli giorni liberi, a nove giorni l'uno dall'altro.
            var giorni = Enumerable.Range(-8, 30).Where(g => g != 3 && g != 12).ToArray();

            Assert.Contains(TipoAvviso.RiposoSettimanale, Tipi(A36, Turni(Slot.Dalle6Alle12, giorni), 6, Slot.Dalle6Alle12));
        }

        [Fact]
        public void Un_giorno_libero_ogni_cinque_basta()
        {
            // Un giorno libero tra due turni 6-12 sono 42 ore: ogni finestra di 14 giorni ne contiene almeno due.
            var giorni = Enumerable.Range(-20, 50).Where(g => ((g % 5) + 5) % 5 != 4).ToArray();

            Assert.DoesNotContain(TipoAvviso.RiposoSettimanale, Tipi(A36, Turni(Slot.Dalle6Alle12, giorni), 0, Slot.Dalle6Alle12));
        }

        [Fact]
        public void L_undicesimo_giorno_di_fila_da_avviso()
        {
            var dieci = Turni(Slot.Dalle6Alle12, Enumerable.Range(0, 10).ToArray());

            var avviso = Assert.Single(
                RegoleContrattuali.ValutaOreERiposi(A36, dieci, Lunedi.AddDays(10), Slot.Dalle6Alle12),
                a => a.Tipo == TipoAvviso.RiposoSettimanale);
            Assert.Contains("11 giorni", avviso.Testo);
        }

        // --- Lavoro notturno ---

        [Fact]
        public void Con_turni_0_6_e_media_oltre_8_ore_c_e_l_avviso_notturno()
        {
            var turni = Turni(Slot.Dalle0Alle6, 0);

            Assert.Contains(TipoAvviso.LavoroNotturno, Tipi(A36, turni, 0, Slot.Dalle12Alle18));
        }

        [Fact]
        public void Con_media_di_6_ore_non_c_e_avviso_notturno()
        {
            Assert.DoesNotContain(TipoAvviso.LavoroNotturno, Tipi(A36, Turni(Slot.Dalle0Alle6, 0, 1), 2, Slot.Dalle0Alle6));
        }

        [Fact]
        public void Senza_turni_0_6_non_si_e_lavoratori_notturni()
        {
            Assert.DoesNotContain(TipoAvviso.LavoroNotturno, Tipi(A36, Turni(Slot.Dalle6Alle12, 0), 0, Slot.Dalle12Alle18));
        }

        [Fact]
        public void Ai_chiamati_non_si_applica_nessuna_di_queste_regole()
        {
            var turni = Turni(Slot.Dalle0Alle6, Enumerable.Range(0, 20).ToArray());

            Assert.Empty(Tipi(Chiamata, turni, 10, Slot.Dalle12Alle18));
        }

        // --- Il servizio, sul seed ---

        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;

        private static Guid IdDi(PortPlannerDbContext contesto, string cognome) =>
            contesto.Dipendenti.Single(d => d.Utente.Cognome == cognome).Id;

        [Fact]
        public async Task Il_modal_di_Giorgio_Neri_ha_sei_righe_e_un_solo_avviso()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var risposta = await ServiziDiTest.Validazione(contesto).Query(
                new RiepilogoVincoliQuery { DipendenteId = IdDi(contesto, "Neri"), Data = Oggi, Istante = IstanteDiProva });

            Assert.Equal(6, risposta.Righe.Count);
            Assert.Equal(1, risposta.RigheConAvviso);
            Assert.Equal(StatoVincolo.ConAvviso, risposta.Righe.Single(r => r.Tipo == TipoAvviso.TurniConsecutivi).Stato);
            Assert.Equal(StatoVincolo.NonApplicabile, risposta.Righe.Single(r => r.Tipo == TipoAvviso.LavoroNotturno).Stato);
        }

        [Fact]
        public async Task Le_righe_di_Giorgio_Neri_hanno_valore_e_spiegazione()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var risposta = await ServiziDiTest.Validazione(contesto).Query(
                new RiepilogoVincoliQuery { DipendenteId = IdDi(contesto, "Neri"), Data = Oggi, Istante = IstanteDiProva });
            RigaVincoloDTO Riga(TipoAvviso tipo) => risposta.Righe.Single(r => r.Tipo == tipo);

            Assert.Equal("24 di 36 h confermate", Riga(TipoAvviso.OreSettimanali).Valore);
            Assert.Equal("Nei limiti", Riga(TipoAvviso.RiposoGiornaliero).Valore);
            Assert.Equal("Gio 19 · 12–18 e Ven 20 · 6–12: 12 h di riposo.", Riga(TipoAvviso.RiposoGiornaliero).Dettaglio);
            Assert.Equal("1 avviso", Riga(TipoAvviso.TurniConsecutivi).Valore);
            Assert.Contains("12 h", Riga(TipoAvviso.TurniConsecutivi).Dettaglio);
            Assert.Equal("Senza turni: Lun 16, Mer 18, Sab 21, Dom 22; al massimo 2 giorni di lavoro di fila.",
                Riga(TipoAvviso.RiposoSettimanale).Dettaglio);
            Assert.Equal("Non applicabile", Riga(TipoAvviso.LavoroNotturno).Valore);
            Assert.Equal("52 di 300 h", Riga(TipoAvviso.StraordinariAnnui).Valore);
        }

        [Fact]
        public async Task Le_ore_di_Giorgio_Neri_comprendono_il_saldo_degli_straordinari()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var risposta = await ServiziDiTest.Validazione(contesto).Query(
                new RiepilogoOreQuery { DipendenteId = IdDi(contesto, "Neri"), Data = Oggi, Istante = IstanteDiProva });

            Assert.Equal(24, risposta.OreSettimana);
            Assert.Equal(24, risposta.OreSettimanaConRichieste);
            Assert.Equal(36, risposta.MonteOre);
            Assert.Equal(52, risposta.StraordinariAnno);
            Assert.Equal(300, risposta.LimiteStraordinari);
        }

        [Fact]
        public async Task Un_chiamato_non_ha_monte_ore_ne_straordinari()
        {
            using var contesto = ContestoDiTest.ConSeed();

            var risposta = await ServiziDiTest.Validazione(contesto).Query(
                new RiepilogoOreQuery { DipendenteId = IdDi(contesto, "Marini"), Data = Oggi, Istante = IstanteDiProva });

            Assert.Null(risposta.MonteOre);
            Assert.Null(risposta.LimiteStraordinari);
            Assert.Equal(0, risposta.StraordinariAnno);
        }

        [Fact]
        public async Task Il_riepilogo_applica_la_data_del_cambio()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = contesto.Dipendenti.Single(d => d.Utente.Cognome == "Neri");

            var prima = await ServiziDiTest.Validazione(contesto).Query(
                new RiepilogoOreQuery { DipendenteId = dipendente.Id, Data = Oggi, Istante = IstanteDiProva });
            dipendente.DataCambioContratto = Oggi.AddDays(100);
            var dopo = await ServiziDiTest.Validazione(contesto).Query(
                new RiepilogoOreQuery { DipendenteId = dipendente.Id, Data = Oggi, Istante = IstanteDiProva });

            Assert.Equal(52, prima.StraordinariAnno);
            Assert.Equal(52, dopo.StraordinariAnno);
        }
    }
}
