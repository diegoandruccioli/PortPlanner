using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Disponibilita;

namespace PortPlanner.Tests
{
    public class DisponibilitaTests
    {
        private static readonly DateOnly Oggi = new(2026, 11, 17);
        private static readonly DateOnly SettimanaTest = new(2030, 1, 7);

        private static PortPlannerDbContext ContestoConSeed()
        {
            var options = new DbContextOptionsBuilder<PortPlannerDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            var contesto = new PortPlannerDbContext(options);
            DataGenerator.Initialize(contesto, Oggi);
            return contesto;
        }

        private static Dipendente Persona(PortPlannerDbContext contesto, string nome) =>
            contesto.Dipendenti.Include(d => d.Utente).Single(d => d.Utente.Nome == nome);

        private static DisponibilitaService Servizio(PortPlannerDbContext contesto) =>
            new(contesto, new AssenzeService(contesto));

        private static List<DisponibilitaGiornoDTO> Giorni(DateOnly inizioSettimana, Func<int, bool> disponibile = null) =>
            Enumerable.Range(0, 7)
                .Select(giorno => new DisponibilitaGiornoDTO
                {
                    Data = inizioSettimana.AddDays(giorno),
                    Disponibile = disponibile?.Invoke(giorno) ?? false
                })
                .ToList();

        [Fact]
        public async Task Salvataggio_e_aggiornamento_sostituiscono_i_sette_giorni()
        {
            using var contesto = ContestoConSeed();
            var luigi = Persona(contesto, "Luigi");
            var servizio = Servizio(contesto);

            var salvata = await servizio.Handle(new SalvaDisponibilitaCommand
            {
                DipendenteId = luigi.Id,
                InizioSettimana = SettimanaTest,
                Oggi = Oggi,
                Giorni = Giorni(SettimanaTest, giorno => giorno == 0)
            });
            var aggiornata = await servizio.Handle(new SalvaDisponibilitaCommand
            {
                DipendenteId = luigi.Id,
                InizioSettimana = SettimanaTest,
                Oggi = Oggi,
                Giorni = Giorni(SettimanaTest, giorno => giorno == 2)
            });

            Assert.Single(salvata.Giorni.Where(g => g.Disponibile));
            Assert.Single(aggiornata.Giorni.Where(g => g.Disponibile));
            Assert.Equal(SettimanaTest.AddDays(2), aggiornata.Giorni.Single(g => g.Disponibile).Data);
            Assert.Equal(7, contesto.DisponibilitaGiorni.Count(d =>
                d.DipendenteId == luigi.Id
                && d.Data >= SettimanaTest && d.Data <= SettimanaTest.AddDays(6)));
        }

        [Fact]
        public async Task Lavoratore_a_contratto_non_puo_salvare_disponibilita()
        {
            using var contesto = ContestoConSeed();
            var anna = Persona(contesto, "Anna");

            var errore = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Servizio(contesto).Handle(new SalvaDisponibilitaCommand
                {
                    DipendenteId = anna.Id,
                    InizioSettimana = SettimanaTest,
                    Oggi = Oggi,
                    Giorni = Giorni(SettimanaTest)
                }));

            Assert.Contains("solo per i lavoratori a chiamata", errore.Message);
            Assert.Empty(contesto.DisponibilitaGiorni.Where(d => d.DipendenteId == anna.Id));
        }

        [Fact]
        public async Task Assenza_approvata_rende_il_giorno_non_disponibile_e_non_modificabile()
        {
            using var contesto = ContestoConSeed();
            var luigi = Persona(contesto, "Luigi");
            var data = SettimanaTest.AddDays(2);
            contesto.Assenze.Add(new Assenza
            {
                DipendenteId = luigi.Id,
                Tipo = TipoAssenza.Ferie,
                Dal = data,
                Al = data,
                Stato = StatoAssenza.Approvata
            });
            await contesto.SaveChangesAsync();
            var servizio = Servizio(contesto);

            var settimana = await servizio.Query(new DisponibilitaSettimanaQuery
            {
                DipendenteId = luigi.Id,
                InizioSettimana = SettimanaTest
            });
            var giorno = settimana.Giorni.Single(g => g.Data == data);
            Assert.False(giorno.Disponibile);
            Assert.False(giorno.Modificabile);
            Assert.True(giorno.HaAssenzaApprovata);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servizio.Handle(new SalvaDisponibilitaCommand
                {
                    DipendenteId = luigi.Id,
                    InizioSettimana = SettimanaTest,
                    Oggi = Oggi,
                    Giorni = Giorni(SettimanaTest, indice => indice == 2)
                }));
            Assert.Empty(contesto.DisponibilitaGiorni.Where(d =>
                d.DipendenteId == luigi.Id && d.Data >= SettimanaTest && d.Data <= SettimanaTest.AddDays(6)));
        }

        [Fact]
        public async Task Giorno_con_turno_assegnato_non_e_modificabile()
        {
            using var contesto = ContestoConSeed();
            var luigi = Persona(contesto, "Luigi");
            var turno = contesto.AssegnazioniPersone
                .Include(a => a.AssegnazioneTeam)
                .First(a => a.DipendenteId == luigi.Id && !a.NonSvolto);
            turno.AssegnazioneTeam.Data = SettimanaTest.AddDays(3);
            await contesto.SaveChangesAsync();
            var servizio = Servizio(contesto);

            var settimana = await servizio.Query(new DisponibilitaSettimanaQuery
            {
                DipendenteId = luigi.Id,
                InizioSettimana = SettimanaTest
            });
            var giorno = settimana.Giorni.Single(g => g.Data == SettimanaTest.AddDays(3));
            Assert.True(giorno.Disponibile);
            Assert.False(giorno.Modificabile);
            Assert.True(giorno.HaTurno);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servizio.Handle(new SalvaDisponibilitaCommand
                {
                    DipendenteId = luigi.Id,
                    InizioSettimana = SettimanaTest,
                    Oggi = Oggi,
                    Giorni = Giorni(SettimanaTest)
                }));
            Assert.Empty(contesto.DisponibilitaGiorni.Where(d =>
                d.DipendenteId == luigi.Id && d.Data >= SettimanaTest && d.Data <= SettimanaTest.AddDays(6)));
        }

        [Fact]
        public async Task Preferenze_salvate_per_entrambi_i_contratti()
        {
            using var contesto = ContestoConSeed();
            var luigi = Persona(contesto, "Luigi");
            var anna = Persona(contesto, "Anna");
            var servizio = Servizio(contesto);

            var preferenzeLuigi = await servizio.Handle(new SalvaPreferenzeSlotCommand
            {
                DipendenteId = luigi.Id,
                Slot = new() { Slot.Dalle0Alle6, Slot.Dalle18Alle24 }
            });
            var preferenzeAnna = await servizio.Handle(new SalvaPreferenzeSlotCommand
            {
                DipendenteId = anna.Id,
                Slot = new() { Slot.Dalle6Alle12 }
            });

            Assert.Equal(new[] { Slot.Dalle0Alle6, Slot.Dalle18Alle24 }, preferenzeLuigi.Slot);
            Assert.Equal(TipoContratto.AChiamata, luigi.TipoContratto);
            Assert.Equal(new[] { Slot.Dalle6Alle12 }, preferenzeAnna.Slot);
            Assert.Equal(TipoContratto.AContratto, anna.TipoContratto);
        }

        [Fact]
        public async Task Slot_duplicato_nelle_preferenze_viene_rifiutato()
        {
            using var contesto = ContestoConSeed();
            var luigi = Persona(contesto, "Luigi");

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Servizio(contesto).Handle(new SalvaPreferenzeSlotCommand
                {
                    DipendenteId = luigi.Id,
                    Slot = new() { Slot.Dalle6Alle12, Slot.Dalle6Alle12 }
                }));

            Assert.Empty(contesto.PreferenzeSlot.Where(p => p.DipendenteId == luigi.Id));
        }

        [Fact]
        public async Task Query_restituisce_i_sette_giorni_della_settimana()
        {
            using var contesto = ContestoConSeed();
            var luigi = Persona(contesto, "Luigi");

            var result = await Servizio(contesto).Query(new DisponibilitaSettimanaQuery
            {
                DipendenteId = luigi.Id,
                InizioSettimana = SettimanaTest
            });

            Assert.Equal(7, result.Giorni.Count);
            Assert.Equal(SettimanaTest, result.Giorni[0].Data);
            Assert.Equal(SettimanaTest.AddDays(6), result.Giorni[^1].Data);
        }

        [Fact]
        public async Task Giorno_passato_e_spento_e_non_modificabile()
        {
            using var contesto = ContestoConSeed();
            var luigi = Persona(contesto, "Luigi");
            var oggi = SettimanaTest.AddDays(3);

            var settimana = await Servizio(contesto).Query(new DisponibilitaSettimanaQuery
            {
                DipendenteId = luigi.Id,
                InizioSettimana = SettimanaTest,
                Oggi = oggi
            });
            var giorno = settimana.Giorni.Single(g => g.Data == SettimanaTest.AddDays(2));

            Assert.False(giorno.Disponibile);
            Assert.False(giorno.Modificabile);
            Assert.True(giorno.GiornoPassato);
        }

        [Fact]
        public async Task Inizio_settimana_non_lunedi_viene_rifiutato()
        {
            using var contesto = ContestoConSeed();
            var luigi = Persona(contesto, "Luigi");
            var inizioNonLunedi = SettimanaTest.AddDays(1);
            var servizio = Servizio(contesto);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servizio.Query(new DisponibilitaSettimanaQuery
                {
                    DipendenteId = luigi.Id,
                    InizioSettimana = inizioNonLunedi,
                    Oggi = Oggi
                }));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servizio.Handle(new SalvaDisponibilitaCommand
                {
                    DipendenteId = luigi.Id,
                    InizioSettimana = inizioNonLunedi,
                    Oggi = Oggi,
                    Giorni = Giorni(inizioNonLunedi)
                }));
        }

        [Fact]
        public async Task Annulla_disponibilita_ripristina_snapshot()
        {
            using var contesto = ContestoConSeed();
            var luigi = Persona(contesto, "Luigi");
            var servizio = Servizio(contesto);
            var precedente = Giorni(SettimanaTest, giorno => giorno == 1);
            var dopoSalvataggio = Giorni(SettimanaTest, giorno => giorno == 4);
            await servizio.Handle(new SalvaDisponibilitaCommand
            {
                DipendenteId = luigi.Id, InizioSettimana = SettimanaTest, Oggi = Oggi, Giorni = precedente
            });
            await servizio.Handle(new SalvaDisponibilitaCommand
            {
                DipendenteId = luigi.Id, InizioSettimana = SettimanaTest, Oggi = Oggi, Giorni = dopoSalvataggio
            });

            var ripristinata = await servizio.Handle(new RipristinaDisponibilitaCommand
            {
                DipendenteId = luigi.Id,
                InizioSettimana = SettimanaTest,
                GiorniPrecedenti = precedente,
                GiorniDopoSalvataggio = dopoSalvataggio
            });

            Assert.Equal(precedente.Where(g => g.Disponibile).Select(g => g.Data),
                ripristinata.Giorni.Where(g => g.Disponibile).Select(g => g.Data));
        }

        [Fact]
        public async Task Annulla_preferenze_ripristina_snapshot()
        {
            using var contesto = ContestoConSeed();
            var luigi = Persona(contesto, "Luigi");
            var servizio = Servizio(contesto);
            var precedenti = new List<Slot> { Slot.Dalle0Alle6, Slot.Dalle12Alle18 };
            var dopoSalvataggio = new List<Slot> { Slot.Dalle6Alle12 };
            await servizio.Handle(new SalvaPreferenzeSlotCommand { DipendenteId = luigi.Id, Slot = precedenti });
            await servizio.Handle(new SalvaPreferenzeSlotCommand { DipendenteId = luigi.Id, Slot = dopoSalvataggio });

            var ripristinate = await servizio.Handle(new RipristinaPreferenzeSlotCommand
            {
                DipendenteId = luigi.Id,
                PreferenzePrecedenti = precedenti,
                PreferenzeDopoSalvataggio = dopoSalvataggio
            });

            Assert.Equal(precedenti, ripristinate.Slot);
        }

        [Fact]
        public async Task Ripristino_disponibilita_rifiuta_stato_modificato()
        {
            using var contesto = ContestoConSeed();
            var luigi = Persona(contesto, "Luigi");
            var servizio = Servizio(contesto);
            var precedente = Giorni(SettimanaTest, giorno => giorno == 1);
            var dopoSalvataggio = Giorni(SettimanaTest, giorno => giorno == 4);
            await servizio.Handle(new SalvaDisponibilitaCommand
            {
                DipendenteId = luigi.Id, InizioSettimana = SettimanaTest, Oggi = Oggi, Giorni = dopoSalvataggio
            });
            var riga = contesto.DisponibilitaGiorni.Single(d =>
                d.DipendenteId == luigi.Id && d.Data == SettimanaTest.AddDays(4));
            riga.Disponibile = false;
            await contesto.SaveChangesAsync();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servizio.Handle(new RipristinaDisponibilitaCommand
                {
                    DipendenteId = luigi.Id,
                    InizioSettimana = SettimanaTest,
                    GiorniPrecedenti = precedente,
                    GiorniDopoSalvataggio = dopoSalvataggio
                }));

            Assert.False(riga.Disponibile);
        }

        [Fact]
        public async Task Ripristino_preferenze_rifiuta_stato_modificato()
        {
            using var contesto = ContestoConSeed();
            var luigi = Persona(contesto, "Luigi");
            var servizio = Servizio(contesto);
            var precedenti = new List<Slot> { Slot.Dalle0Alle6 };
            var dopoSalvataggio = new List<Slot> { Slot.Dalle6Alle12 };
            await servizio.Handle(new SalvaPreferenzeSlotCommand { DipendenteId = luigi.Id, Slot = dopoSalvataggio });
            contesto.PreferenzeSlot.Single(p => p.DipendenteId == luigi.Id).Slot = Slot.Dalle18Alle24;
            await contesto.SaveChangesAsync();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servizio.Handle(new RipristinaPreferenzeSlotCommand
                {
                    DipendenteId = luigi.Id,
                    PreferenzePrecedenti = precedenti,
                    PreferenzeDopoSalvataggio = dopoSalvataggio
                }));

            Assert.Equal(Slot.Dalle18Alle24, contesto.PreferenzeSlot.Single(p => p.DipendenteId == luigi.Id).Slot);
        }

        [Fact]
        public async Task Servizio_rifiuta_salvataggio_fuori_intervallo()
        {
            using var contesto = ContestoConSeed();
            var luigi = Persona(contesto, "Luigi");
            var fuoriIntervallo = DisponibilitaService.InizioSettimana(Oggi).AddDays(91);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Servizio(contesto).Handle(new SalvaDisponibilitaCommand
                {
                    DipendenteId = luigi.Id,
                    InizioSettimana = fuoriIntervallo,
                    Oggi = Oggi,
                    Giorni = Giorni(fuoriIntervallo, giorno => giorno == 2)
                }));

            Assert.Empty(contesto.DisponibilitaGiorni.Where(d => d.DipendenteId == luigi.Id));
        }

        [Fact]
        public async Task Settimana_passata_si_legge_ma_non_si_modifica()
        {
            using var contesto = ContestoConSeed();
            var luigi = Persona(contesto, "Luigi");
            var settimanaPassata = new DateOnly(2026, 11, 9);
            var servizio = Servizio(contesto);

            var letta = await servizio.Query(new DisponibilitaSettimanaQuery
            {
                DipendenteId = luigi.Id,
                InizioSettimana = settimanaPassata
            });
            Assert.Equal(7, letta.Giorni.Count);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servizio.Handle(new SalvaDisponibilitaCommand
                {
                    DipendenteId = luigi.Id,
                    InizioSettimana = settimanaPassata,
                    Oggi = Oggi,
                    Giorni = Giorni(settimanaPassata, _ => true)
                }));
            Assert.Empty(contesto.DisponibilitaGiorni.Where(d =>
                d.DipendenteId == luigi.Id && d.Data >= settimanaPassata && d.Data <= settimanaPassata.AddDays(6)));
        }
    }
}
