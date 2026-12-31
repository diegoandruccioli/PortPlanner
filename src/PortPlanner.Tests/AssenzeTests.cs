using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Infrastructure;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Notifiche;
using PortPlanner.Services.Shared;

namespace PortPlanner.Tests
{
    public class AssenzeTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly DateTimeOffset Istante = new(2026, 11, 17, 0, 0, 0, TimeSpan.Zero);

        private static Dipendente Persona(PortPlannerDbContext contesto, string nome) =>
            contesto.Dipendenti
                .Include(d => d.Utente)
                .Single(d => d.Utente.Nome == nome);

        private static Guid SupervisoreId(PortPlannerDbContext contesto) =>
            contesto.Utenti.Single(u => u.IsSupervisore).Id;

        private static Task<AssenzaDTO> Richiedi(
            PortPlannerDbContext contesto,
            Dipendente dipendente,
            TipoAssenza tipo,
            int dal,
            int al) =>
            ServiziDiTest.Assenze(contesto).Handle(new RichiediAssenzaCommand
            {
                DipendenteId = dipendente.Id,
                Tipo = tipo,
                Dal = Oggi.AddDays(dal),
                Al = Oggi.AddDays(al),
                RichiedenteId = dipendente.UtenteId,
                Istante = Istante
            });

        [Fact]
        public async Task Le_assenze_del_periodo_coincidono_con_quelle_chieste_giorno_per_giorno()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var servizio = ServiziDiTest.Assenze(contesto);

            var periodo = await servizio.Query(new AssenzeDelPeriodoQuery { Dal = Oggi.AddDays(-7), Al = Oggi.AddDays(30) });

            Assert.Equal(38, periodo.Count);
            Assert.Contains(periodo.Values, v => v.Count > 0);
            foreach (var (data, assenti) in periodo)
            {
                var delGiorno = await Assenza.DelGiorno(contesto, new AssenzeDelGiornoQuery { Data = data });
                Assert.Equal(
                    delGiorno.Select(a => (a.DipendenteId, a.Tipo, a.Dal, a.Al)).OrderBy(a => a.DipendenteId),
                    assenti.Select(a => (a.DipendenteId, a.Tipo, a.Dal, a.Al)).OrderBy(a => a.DipendenteId));
            }
        }

        [Fact]
        public void Seed_contiene_quattro_assenze()
        {
            using var contesto = ContestoDiTest.ConSeed();

            Assert.Equal(4, contesto.Assenze.Count());
        }

        [Fact]
        public async Task Richiedi_accetta_un_periodo_di_un_solo_giorno()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Elena");
            var data = Oggi.AddDays(30);

            var assenza = await ServiziDiTest.Assenze(contesto).Handle(new RichiediAssenzaCommand
            {
                DipendenteId = dipendente.Id,
                Tipo = TipoAssenza.Ferie,
                Dal = data,
                Al = data,
                RichiedenteId = dipendente.UtenteId,
                Istante = Istante
            });

            Assert.Equal(data, assenza.Dal);
            Assert.Equal(data, assenza.Al);
            Assert.Equal(StatoAssenza.InAttesa, assenza.Stato);
        }

        [Theory]
        [InlineData(TipoAssenza.Ferie)]
        [InlineData(TipoAssenza.Permesso)]
        public async Task Richiedi_non_crea_notifiche_di_malattia(TipoAssenza tipo)
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Elena");
            var notifichePrima = await contesto.Notifiche
                .CountAsync(n => n.DipendenteId == dipendente.Id && n.Tipo == TipoNotifica.MalattiaRegistrata);

            await Richiedi(contesto, dipendente, tipo, 30, 30);

            Assert.Equal(notifichePrima, await contesto.Notifiche
                .CountAsync(n => n.DipendenteId == dipendente.Id && n.Tipo == TipoNotifica.MalattiaRegistrata));
        }

        [Fact]
        public async Task Richiesta_assenza_riguarda_solo_dipendente()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Elena");
            var altroDipendente = contesto.Dipendenti.First(d => d.Id != dipendente.Id);
            var data = Oggi.AddDays(30);

            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Assenze(contesto).Handle(new RichiediAssenzaCommand
                {
                    DipendenteId = dipendente.Id,
                    Tipo = TipoAssenza.Ferie,
                    Dal = data,
                    Al = data,
                    RichiedenteId = altroDipendente.UtenteId,
                    Istante = Istante
                }));

            Assert.Equal("Solo il dipendente interessato può richiedere un'assenza.", errore.Message);
            Assert.Empty(contesto.Assenze.Where(a => a.DipendenteId == dipendente.Id && a.Dal == data));
        }

        [Fact]
        public async Task Richiedi_rifiuta_un_periodo_invertito()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Elena");

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Assenze(contesto).Handle(new RichiediAssenzaCommand
                {
                    DipendenteId = dipendente.Id,
                    Tipo = TipoAssenza.Ferie,
                    Dal = Oggi.AddDays(2),
                    Al = Oggi.AddDays(1),
                    RichiedenteId = dipendente.UtenteId,
                    Istante = Istante
                }));
        }

        [Fact]
        public async Task Richiedi_rifiuta_la_malattia_che_va_registrata()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Elena");

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                Richiedi(contesto, dipendente, TipoAssenza.Malattia, 30, 30));
        }

        [Fact]
        public async Task RegistraMalattia_crea_un_assenza_approvata_con_decisore_e_istante()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Elena");

            var assenza = await ServiziDiTest.Assenze(contesto).Handle(new RegistraMalattiaCommand
            {
                DipendenteId = dipendente.Id,
                Dal = Oggi.AddDays(30),
                Al = Oggi.AddDays(31),
                DecisoreId = SupervisoreId(contesto),
                Istante = Istante
            });

            Assert.Equal(TipoAssenza.Malattia, assenza.Tipo);
            Assert.Equal(StatoAssenza.Approvata, assenza.Stato);
            Assert.Equal(SupervisoreId(contesto), assenza.DecisoreId);
            Assert.Equal(Istante, assenza.DecisaIl);
        }

        [Fact]
        public async Task Approva_e_Rifiuta_rifiutano_assenze_gia_decise()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var servizio = ServiziDiTest.Assenze(contesto);
            var anna = Persona(contesto, "Anna");
            var approvata = contesto.Assenze.Single(a =>
                a.DipendenteId == anna.Id && a.Stato == StatoAssenza.Approvata);
            var rifiutata = contesto.Assenze.Single(a => a.Stato == StatoAssenza.Rifiutata);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizio.Handle(new ApprovaAssenzaCommand
                {
                    AssenzaId = approvata.Id,
                    DecisoreId = SupervisoreId(contesto),
                    Istante = Istante
                }));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                servizio.Handle(new RifiutaAssenzaCommand
                {
                    AssenzaId = rifiutata.Id,
                    DecisoreId = SupervisoreId(contesto),
                    Istante = Istante
                }));
        }

        [Fact]
        public async Task Capogruppo_non_puo_decidere_un_assenza()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Elena");
            var richiesta = await Richiedi(contesto, dipendente, TipoAssenza.Permesso, 30, 30);
            var capogruppoId = Persona(contesto, "Anna").UtenteId;

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Assenze(contesto).Handle(new ApprovaAssenzaCommand
                {
                    AssenzaId = richiesta.Id,
                    DecisoreId = capogruppoId,
                    Istante = Istante
                }));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Assenze(contesto).Handle(new RifiutaAssenzaCommand
                {
                    AssenzaId = richiesta.Id,
                    DecisoreId = capogruppoId,
                    Istante = Istante
                }));
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                ServiziDiTest.Assenze(contesto).Handle(new RegistraMalattiaCommand
                {
                    DipendenteId = dipendente.Id,
                    Dal = Oggi.AddDays(40),
                    Al = Oggi.AddDays(40),
                    DecisoreId = capogruppoId,
                    Istante = Istante
                }));

            Assert.Equal(StatoAssenza.InAttesa, contesto.Assenze.Single(a => a.Id == richiesta.Id).Stato);
        }

        [Fact]
        public async Task Rifiuta_conserva_il_motivo_facoltativo()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Elena");
            var richiesta = await Richiedi(contesto, dipendente, TipoAssenza.Ferie, 30, 31);

            var rifiutata = await ServiziDiTest.Assenze(contesto).Handle(new RifiutaAssenzaCommand
            {
                AssenzaId = richiesta.Id,
                DecisoreId = SupervisoreId(contesto),
                MotivoRifiuto = "Copertura insufficiente",
                Istante = Istante
            });

            Assert.Equal(StatoAssenza.Rifiutata, rifiutata.Stato);
            Assert.Equal("Copertura insufficiente", rifiutata.MotivoRifiuto);
            Assert.Equal(SupervisoreId(contesto), rifiutata.DecisoreId);
            Assert.Equal(Istante, rifiutata.DecisaIl);
        }

        [Fact]
        public async Task Rifiuta_accetta_un_motivo_vuoto()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Elena");
            var richiesta = await Richiedi(contesto, dipendente, TipoAssenza.Permesso, 30, 30);

            var rifiutata = await ServiziDiTest.Assenze(contesto).Handle(new RifiutaAssenzaCommand
            {
                AssenzaId = richiesta.Id,
                DecisoreId = SupervisoreId(contesto),
                Istante = Istante
            });

            Assert.Equal(StatoAssenza.Rifiutata, rifiutata.Stato);
            Assert.Null(rifiutata.MotivoRifiuto);
        }

        [Fact]
        public async Task Approva_lascia_le_assegnazioni_e_restituisce_solo_i_turni_futuri()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Giorgio");
            var turniOriginali = contesto.AssegnazioniPersone
                .Where(p => p.DipendenteId == dipendente.Id)
                .Select(p => p.Id)
                .OrderBy(id => id)
                .ToArray();
            var richiesta = await Richiedi(contesto, dipendente, TipoAssenza.Ferie, 0, 3);
            var istante = RichiesteTempo.InizioSlot(Oggi, Slot.Dalle6Alle12).AddMinutes(1);

            var esito = await ServiziDiTest.Assenze(contesto).Handle(new ApprovaAssenzaCommand
            {
                AssenzaId = richiesta.Id,
                DecisoreId = SupervisoreId(contesto),
                Istante = istante
            });

            var turniDopo = contesto.AssegnazioniPersone
                .Where(p => p.DipendenteId == dipendente.Id)
                .Select(p => p.Id)
                .OrderBy(id => id)
                .ToArray();
            Assert.Equal(turniOriginali, turniDopo);
            Assert.Equal(3, esito.TurniScoperti.Count);
            Assert.DoesNotContain(esito.TurniScoperti, t => t.Data == Oggi);
            Assert.Contains(esito.TurniScoperti, t => t.Data == Oggi.AddDays(2));
            Assert.Contains(esito.TurniScoperti, t => t.Data == Oggi.AddDays(3));
        }

        [Fact]
        public async Task Query_turni_include_i_bordi_inclusi_del_periodo()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Giorgio");

            var turni = await ServiziDiTest.Assenze(contesto).Query(new TurniCoinvoltiAssenzaQuery
            {
                DipendenteId = dipendente.Id,
                Dal = Oggi,
                Al = Oggi.AddDays(2)
            });

            Assert.Contains(turni, t => t.Data == Oggi);
            Assert.Contains(turni, t => t.Data == Oggi.AddDays(2));
            Assert.DoesNotContain(turni, t => t.Data == Oggi.AddDays(3));
        }

        [Fact]
        public async Task Approva_un_assenza_senza_turni_restituisce_lista_vuota()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Marta");
            var richiesta = await Richiedi(contesto, dipendente, TipoAssenza.Permesso, 20, 20);

            var esito = await ServiziDiTest.Assenze(contesto).Handle(new ApprovaAssenzaCommand
            {
                AssenzaId = richiesta.Id,
                DecisoreId = SupervisoreId(contesto),
                Istante = Istante
            });

            Assert.Empty(esito.TurniScoperti);
        }

        [Fact]
        public async Task Query_turni_esclude_quelli_segnati_non_svolti()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Giorgio");
            var turno = contesto.AssegnazioniPersone
                .Include(p => p.AssegnazioneTeam)
                .Single(p => p.DipendenteId == dipendente.Id && p.AssegnazioneTeam.Data == Oggi);
            turno.NonSvolto = true;
            await contesto.SaveChangesAsync();

            var turni = await ServiziDiTest.Assenze(contesto).Query(new TurniCoinvoltiAssenzaQuery
            {
                DipendenteId = dipendente.Id,
                Dal = Oggi,
                Al = Oggi
            });

            Assert.Empty(turni);
        }

        [Theory]
        [InlineData("Sara", 6)]
        [InlineData("Anna", 3)]
        public async Task Richiedi_rifiuta_sovrapposizioni_in_attesa_o_approvate(string nome, int offset)
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, nome);

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() =>
                Richiedi(contesto, dipendente, TipoAssenza.Permesso, offset, offset));
        }

        [Fact]
        public async Task Richiedi_accetta_sovrapposizione_con_assenza_rifiutata()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Giorgio");

            var richiesta = await Richiedi(contesto, dipendente, TipoAssenza.Permesso, 10, 10);

            Assert.Equal(StatoAssenza.InAttesa, richiesta.Stato);
        }

        [Fact]
        public async Task RegistraMalattia_accetta_sovrapposizione_con_ferie()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var anna = Persona(contesto, "Anna");

            var malattia = await ServiziDiTest.Assenze(contesto).Handle(new RegistraMalattiaCommand
            {
                DipendenteId = anna.Id,
                Dal = Oggi.AddDays(3),
                Al = Oggi.AddDays(3),
                DecisoreId = SupervisoreId(contesto),
                Istante = Istante
            });

            Assert.Equal(StatoAssenza.Approvata, malattia.Stato);
            Assert.Equal(2, contesto.Assenze.Count(a =>
                a.DipendenteId == anna.Id && a.Dal <= Oggi.AddDays(3) && a.Al >= Oggi.AddDays(3)));
        }

        [Fact]
        public async Task Query_capogruppi_restituisce_solo_approvati_nei_giorni_con_turni_del_team()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var luisa = Persona(contesto, "Luisa");
            var team1 = contesto.Team.Single(t => t.CapogruppoId == luisa.Id);
            contesto.Assenze.Add(new Assenza
            {
                DipendenteId = luisa.Id,
                Tipo = TipoAssenza.Ferie,
                Dal = Oggi,
                Al = Oggi,
                Stato = StatoAssenza.InAttesa
            });
            await contesto.SaveChangesAsync();

            var assenti = await Assenza.CapogruppiAssenti(contesto, new CapogruppiAssentiQuery
            {
                Dal = Oggi,
                Al = Oggi.AddDays(3)
            });
            var anna = Persona(contesto, "Anna");
            var team2 = contesto.Team.Single(t => t.CapogruppoId == anna.Id);

            Assert.DoesNotContain(assenti, a => a.TeamId == team1.Id);
            Assert.Contains(assenti, a => a.TeamId == team2.Id && a.Data == Oggi.AddDays(2));
            Assert.Contains(assenti, a => a.TeamId == team2.Id && a.Data == Oggi.AddDays(3));
            Assert.DoesNotContain(assenti, a => a.TeamId == team2.Id && a.Data == Oggi.AddDays(1));

            // Ogni riga dice anche dove lavora il team: nome e sito della barca assegnata quel giorno.
            Assert.All(assenti.Where(a => a.TeamId == team2.Id), a =>
            {
                Assert.Equal(team2.Nome, a.TeamNome);
                Assert.True(contesto.AssegnazioniTeam.Any(x =>
                    x.TeamId == team2.Id && x.Data == a.Data && x.Barca.SitoId == a.SitoId));
            });
        }

        [Theory]
        [InlineData(TipoAssenza.Ferie, StatoAssenza.Approvata, false, TipoNotifica.FerieApprovate)]
        [InlineData(TipoAssenza.Ferie, StatoAssenza.Approvata, true, TipoNotifica.FerieApprovate)]
        [InlineData(TipoAssenza.Permesso, StatoAssenza.Approvata, false, TipoNotifica.PermessoApprovato)]
        [InlineData(TipoAssenza.Permesso, StatoAssenza.Approvata, true, TipoNotifica.PermessoApprovato)]
        [InlineData(TipoAssenza.Ferie, StatoAssenza.Rifiutata, false, TipoNotifica.FerieRifiutate)]
        [InlineData(TipoAssenza.Ferie, StatoAssenza.Rifiutata, true, TipoNotifica.FerieRifiutate)]
        [InlineData(TipoAssenza.Permesso, StatoAssenza.Rifiutata, false, TipoNotifica.PermessoRifiutato)]
        [InlineData(TipoAssenza.Permesso, StatoAssenza.Rifiutata, true, TipoNotifica.PermessoRifiutato)]
        public async Task Annulla_decisione_ritira_o_corregge_solo_la_notifica_corrispondente(
            TipoAssenza tipo, StatoAssenza stato, bool letto, TipoNotifica tipoNotifica)
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = Persona(contesto, "Elena");
            var richiesta = await Richiedi(contesto, dipendente, tipo, 30, 31);
            var servizio = ServiziDiTest.Assenze(contesto);

            if (stato == StatoAssenza.Approvata)
            {
                await servizio.Handle(new ApprovaAssenzaCommand
                {
                    AssenzaId = richiesta.Id,
                    DecisoreId = SupervisoreId(contesto),
                    Istante = Istante
                });
            }
            else
            {
                await servizio.Handle(new RifiutaAssenzaCommand
                {
                    AssenzaId = richiesta.Id,
                    DecisoreId = SupervisoreId(contesto),
                    Istante = Istante
                });
            }

            var originale = await contesto.Notifiche.SingleAsync(n =>
                n.DipendenteId == dipendente.Id && n.Tipo == tipoNotifica && n.Data == Istante);
            originale.Letto = letto;
            var altraData = Istante.AddMinutes(1);
            var altraTipo = tipoNotifica == TipoNotifica.FerieApprovate
                ? TipoNotifica.PermessoApprovato
                : TipoNotifica.FerieApprovate;
            contesto.Notifiche.AddRange(
                new Notifica
                {
                    DipendenteId = dipendente.Id,
                    Tipo = tipoNotifica,
                    Titolo = "Altra decisione",
                    Data = altraData
                },
                new Notifica
                {
                    DipendenteId = dipendente.Id,
                    Tipo = altraTipo,
                    Titolo = "Altro tipo",
                    Data = Istante
                },
                new Notifica
                {
                    DipendenteId = Persona(contesto, "Anna").Id,
                    Tipo = tipoNotifica,
                    Titolo = "Altro dipendente",
                    Data = Istante
                });
            await contesto.SaveChangesAsync();

            var nonLettePrima = await ServiziDiTest.Notifiche(contesto).Query(new ContaNotificheNonLetteQuery { DipendenteId = dipendente.Id });
            await servizio.Handle(new AnnullaDecisioneAssenzaCommand
            {
                AssenzaId = richiesta.Id,
                DecisoreId = SupervisoreId(contesto),
                StatoPrima = StatoAssenza.InAttesa,
                StatoDopo = stato,
                Istante = Istante.AddHours(1)
            });

            var notifiche = await contesto.Notifiche
                .Where(n => n.DipendenteId == dipendente.Id)
                .ToListAsync();
            var originaleDopo = notifiche.SingleOrDefault(n => n.Id == originale.Id);
            if (letto)
            {
                Assert.NotNull(originaleDopo);
                Assert.True(originaleDopo.Letto);
                var correzione = Assert.Single(notifiche.Where(n =>
                    n.Tipo == (TipoNotifica)14 && n.Data == Istante.AddHours(1)));
                Assert.False(correzione.Letto);
                Assert.Equal("Decisione annullata", correzione.Titolo);
                Assert.Equal(
                    $"La richiesta di {(tipo == TipoAssenza.Ferie ? "ferie" : "permesso")} 17/12/2026 – 18/12/2026 è tornata in attesa.",
                    correzione.Dettaglio);
                Assert.Equal("/Dipendente/Turni", correzione.Link);
            }
            else
            {
                Assert.Null(originaleDopo);
                Assert.DoesNotContain(notifiche, n => n.Tipo == (TipoNotifica)14);
            }

            Assert.Contains(notifiche, n => n.Tipo == tipoNotifica && n.Data == altraData);
            Assert.Contains(notifiche, n => n.Tipo == altraTipo && n.Data == Istante);
            Assert.Equal(letto ? nonLettePrima + 1 : nonLettePrima - 1,
                await ServiziDiTest.Notifiche(contesto).Query(new ContaNotificheNonLetteQuery { DipendenteId = dipendente.Id }));
            Assert.Contains(contesto.Notifiche, n =>
                n.DipendenteId == Persona(contesto, "Anna").Id && n.Titolo == "Altro dipendente");

            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(
                new AnnullaDecisioneAssenzaCommand
                {
                    AssenzaId = richiesta.Id,
                    DecisoreId = SupervisoreId(contesto),
                    StatoPrima = StatoAssenza.InAttesa,
                    StatoDopo = stato,
                    Istante = Istante.AddHours(2)
                }));
        }
    }
}
