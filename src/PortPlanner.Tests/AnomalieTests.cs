using System.Linq;
using PortPlanner.Domain;
using PortPlanner.Services.Shared;

namespace PortPlanner.Tests
{
    public class AnomalieTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;

        [Theory]
        [InlineData(-1, "Patente gru scaduta il 16/11")]
        [InlineData(0, "Patente gru in scadenza il 17/11")]
        [InlineData(30, "Patente gru in scadenza il 17/12")]
        [InlineData(31, null)]
        public void La_patente_e_in_scadenza_negli_ultimi_30_giorni_e_scaduta_dal_giorno_dopo(int giorni, string testo)
        {
            var dipendente = new Dipendente { DataInizioContratto = Oggi.AddYears(-1) };
            dipendente.Patenti.Add(new Patente { Tipo = TipoPatente.Gru, Scadenza = Oggi.AddDays(giorni) });

            Assert.Equal(testo, dipendente.AnomalieAnagraficheAl(Oggi).SingleOrDefault());
        }

        [Fact]
        public void Il_primo_giorno_di_contratto_non_e_una_anomalia()
        {
            var dipendente = new Dipendente { DataInizioContratto = Oggi };

            Assert.Empty(dipendente.AnomalieAnagraficheAl(Oggi));
        }

        [Fact]
        public void Senza_data_di_fine_il_contratto_non_scade_mai()
        {
            var dipendente = new Dipendente { DataInizioContratto = Oggi.AddYears(-1), DataFineContratto = null };
            var lontano = Oggi.AddYears(50);

            Assert.False(dipendente.ContrattoScadutoAl(lontano));
            Assert.Empty(dipendente.AnomalieAnagraficheAl(lontano));
        }

        [Fact]
        public void Le_anomalie_elencano_prima_le_patenti_e_poi_il_contratto()
        {
            var dipendente = new Dipendente { DataInizioContratto = Oggi.AddYears(-1), DataFineContratto = Oggi.AddDays(-1) };
            dipendente.Patenti.Add(new Patente { Tipo = TipoPatente.Muletto, Scadenza = Oggi.AddDays(-1) });
            dipendente.Patenti.Add(new Patente { Tipo = TipoPatente.Gru, Scadenza = Oggi.AddDays(10) });

            Assert.Equal(new[]
            {
                "Patente gru in scadenza il 27/11",
                "Patente muletto scaduta il 16/11",
                "Contratto scaduto il 16/11"
            }, dipendente.AnomalieAnagraficheAl(Oggi));
        }

        [Fact]
        public void Le_anomalie_di_turno_aggiungono_in_fondo_quella_dell_assegnazione()
        {
            var dipendente = new Dipendente { RuoloPrincipale = Ruolo.Operaio, DataInizioContratto = Oggi.AddYears(-1), DataFineContratto = Oggi.AddDays(-1) };

            Assert.Equal(new[]
            {
                "Contratto scaduto il 16/11",
                "Assegnato come gruista senza competenza né patente gru"
            }, dipendente.AnomalieDiTurno(Ruolo.Gruista, Oggi));
        }

        [Fact]
        public void Le_anomalie_di_turno_sono_solo_quelle_anagrafiche_se_l_assegnazione_va_bene()
        {
            var dipendente = new Dipendente { DataInizioContratto = Oggi.AddYears(-1), DataFineContratto = Oggi.AddDays(-1) };

            Assert.Equal(new[] { "Contratto scaduto il 16/11" }, dipendente.AnomalieDiTurno(Ruolo.Operaio, Oggi));
        }
    }
}
