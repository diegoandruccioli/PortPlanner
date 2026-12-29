using PortPlanner.Infrastructure;
using PortPlanner.Services.Richieste;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Avvisi;

namespace PortPlanner.Tests
{
    public partial class RichiesteTests
    {
        [Theory]
        [InlineData(true, "scaduto")]
        [InlineData(false, "scaduto")]
        [InlineData(true, "non iniziato")]
        [InlineData(false, "non iniziato")]
        [InlineData(true, "assenza")]
        [InlineData(false, "assenza")]
        public async Task Accettazione_rifiutata_se_il_lavoratore_non_e_piu_richiedibile(bool supervisore, string condizione)
        {
            using var ambiente = new Ambiente();
            var comando = NuovoComando(ambiente);
            comando.Istante = PrimaDelloSlot.AddDays(-2);
            var validazione = new ValutaTurnoQuery
            {
                DipendenteId = comando.DipendenteId, Data = comando.Data, Slot = comando.Slot, Istante = comando.Istante
            };
            Assert.Empty((await ServiziDiTest.Validazione(ambiente.Db).Query(validazione)).AvvisiForti);
            var richiesta = await Crea(ambiente, comando);

            switch (condizione)
            {
                case "scaduto":
                    ambiente.Persona.DataFineContratto = DataRichiesta.AddDays(-1);
                    break;
                case "non iniziato":
                    ambiente.Persona.DataInizioContratto = DataRichiesta.AddDays(1);
                    break;
                case "assenza":
                    ambiente.Db.Assenze.Add(new Assenza
                    {
                        DipendenteId = ambiente.Persona.Id, Dal = DataRichiesta, Al = DataRichiesta,
                        Stato = StatoAssenza.Approvata, Tipo = TipoAssenza.Malattia
                    });
                    break;
            }
            await ambiente.Db.SaveChangesAsync();

            var decisore = supervisore ? ambiente.Supervisore.Id : ambiente.Destinatario.Id;
            var errore = await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Accetta(ambiente, richiesta.Id, decisore));
            Assert.Contains("non è più disponibile per il turno richiesto", errore.Message);
            var pendente = Assert.Single(ambiente.Db.Richieste);
            Assert.Equal(StatoRichiesta.InAttesa, pendente.Stato);
            Assert.Null(pendente.DecisoreId);
            Assert.Null(pendente.DecisaIl);
            Assert.Null(pendente.DecisioneId);
            Assert.Null(pendente.AssegnazionePersonaId);
            Assert.Empty(ambiente.Db.AssegnazioniPersone);
            Assert.Empty(ambiente.Db.Avvisi);
            Assert.Empty(ambiente.Db.Notifiche);
            Assert.False(ambiente.Db.ChangeTracker.HasChanges());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Accettazione_con_avvisi_e_undo_limitato_alla_decisione(bool supervisore)
        {
            using var ambiente = new Ambiente();
            await AggiungiTurnoConfermato(ambiente, Slot.Dalle6Alle12);
            var richiesta = await Crea(ambiente);
            var servizio = ServiziDiTest.Richieste(ambiente.Db);
            var elenco = await servizio.Query(new RichiesteRicevuteQuery { Istante = PrimaDelloSlot });
            Assert.Contains(Assert.Single(elenco.Righe).Avvisi, a => a.Contains("h di lavoro consecutive"));

            var decisore = supervisore ? ambiente.Supervisore.Id : ambiente.Destinatario.Id;
            var accettata = await Accetta(ambiente, richiesta.Id, decisore);
            var avvisi = ambiente.Db.Avvisi.Where(a => a.DecisioneRichiestaId == accettata.DecisioneId).ToList();
            Assert.Contains(avvisi, a => a.Tipo == TipoAvvisoInformativo.EsitoRichiesta
                && a.CapogruppoId == ambiente.Richiedente.Dipendente.Id && a.Titolo.StartsWith("Richiesta accettata"));
            Assert.Equal(2, avvisi.Count(a => a.Tipo == TipoAvvisoInformativo.MembroAssegnatoAdAltroTeamPerSlot));
            Assert.Contains(avvisi, a => a.Tipo == TipoAvvisoInformativo.MembroAssegnatoAdAltroTeamPerSlot
                && a.CapogruppoId == ambiente.Persona.Id);
            Assert.Contains(avvisi, a => a.Tipo == TipoAvvisoInformativo.MembroAssegnatoAdAltroTeamPerSlot
                && a.CapogruppoId == ambiente.Richiedente.Dipendente.Id);
            Assert.Equal(supervisore, avvisi.Any(a => a.Tipo == TipoAvvisoInformativo.VincoloContrattualeViolato
                && a.CapogruppoId == ambiente.Persona.Id));

            ambiente.Db.Avvisi.Add(new Avviso
            {
                CapogruppoId = ambiente.Richiedente.Dipendente.Id, Tipo = TipoAvvisoInformativo.EsitoRichiesta,
                Titolo = "Avviso precedente", Data = PrimaDelloSlot
            });
            await ambiente.Db.SaveChangesAsync();
            var annullata = await servizio.Handle(new AnnullaAccettazioneCommand
            {
                RichiestaId = richiesta.Id, DecisoreId = decisore, Istante = PrimaDelloSlot, DecisioneId = accettata.DecisioneId
            });
            Assert.Equal(StatoRichiesta.InAttesa, annullata.Stato);
            Assert.DoesNotContain(ambiente.Db.AssegnazioniPersone, p => p.Id == accettata.AssegnazionePersonaId);
            Assert.Equal("Avviso precedente", Assert.Single(ambiente.Db.Avvisi).Titolo);
        }

        [Fact]
        public async Task Accettazione_senza_team_avvisa_il_solo_capogruppo_ricevente_del_cambio()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente, NuovoComando(ambiente, ambiente.PersonaSenzaTeam.Id));
            await Accetta(ambiente, richiesta.Id, ambiente.Supervisore.Id);
            var cambio = Assert.Single(ambiente.Db.Avvisi.Where(a => a.Tipo == TipoAvvisoInformativo.MembroAssegnatoAdAltroTeamPerSlot));
            Assert.Equal(ambiente.Richiedente.Dipendente.Id, cambio.CapogruppoId);
            Assert.DoesNotContain(ambiente.Db.Avvisi, a => a.Tipo == TipoAvvisoInformativo.VincoloContrattualeViolato);
        }

        [Fact]
        public async Task Il_cambio_di_team_genera_un_solo_avviso_se_i_due_capigruppo_coincidono()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente, NuovoComando(ambiente, richiedenteId: ambiente.Supervisore.Id));
            ambiente.TeamRichiedente.CapogruppoId = ambiente.Persona.Id;
            await ambiente.Db.SaveChangesAsync();

            await Accetta(ambiente, richiesta.Id, ambiente.Supervisore.Id);
            var cambio = Assert.Single(ambiente.Db.Avvisi.Where(a => a.Tipo == TipoAvvisoInformativo.MembroAssegnatoAdAltroTeamPerSlot));
            Assert.Equal(ambiente.Persona.Id, cambio.CapogruppoId);
        }

        [Fact]
        public async Task La_scadenza_non_invia_avvisi_a_chi_non_e_piu_capogruppo()
        {
            using var ambiente = new Ambiente();
            await Crea(ambiente);
            ambiente.TeamRichiedente.DataArchiviazione = PrimaDelloSlot;
            await ambiente.Db.SaveChangesAsync();

            var scadenza = await ServiziDiTest.Richieste(ambiente.Db).Handle(new ScadiRichiesteCommand { Istante = InizioSlot });
            Assert.Single(scadenza.Richieste);
            Assert.Empty(ambiente.Db.Avvisi);
        }

        [Fact]
        public async Task Il_rifiuto_notifica_il_richiedente_e_un_undo_obsoleto_non_rimuove_il_nuovo_avviso()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            var servizio = ServiziDiTest.Richieste(ambiente.Db);
            var comando = new RifiutaRichiestaCommand
            {
                RichiestaId = richiesta.Id, DecisoreId = ambiente.Supervisore.Id, Istante = PrimaDelloSlot
            };
            var prima = await servizio.Handle(comando);
            var annulla = new AnnullaRifiutoCommand
            {
                RichiestaId = richiesta.Id, DecisoreId = comando.DecisoreId, Istante = PrimaDelloSlot, DecisioneId = prima.DecisioneId
            };
            Assert.Equal(StatoRichiesta.InAttesa, (await servizio.Handle(annulla)).Stato);
            Assert.Empty(ambiente.Db.Avvisi);
            var seconda = await servizio.Handle(comando);
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => servizio.Handle(annulla));
            var avviso = Assert.Single(ambiente.Db.Avvisi);
            Assert.Equal(seconda.DecisioneId, avviso.DecisioneRichiestaId);
            Assert.Equal(ambiente.Richiedente.Dipendente.Id, avviso.CapogruppoId);
            Assert.StartsWith("Richiesta rifiutata", avviso.Titolo);
        }

        [Fact]
        public async Task La_scadenza_al_confine_invia_un_solo_esito_e_aggiorna_i_contatori()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            var servizio = ServiziDiTest.Richieste(ambiente.Db);
            Assert.Empty((await servizio.Handle(new ScadiRichiesteCommand { Istante = PrimaDelloSlot })).Richieste);
            Assert.Equal(1, await servizio.Query(new ContaRichiesteInAttesaQuery { CapogruppoId = ambiente.Persona.Id }));
            var risultati = await Task.WhenAll(
                ServiziDiTest.Richieste(ambiente.Db).Handle(new ScadiRichiesteCommand { Istante = InizioSlot }),
                ServiziDiTest.Richieste(ambiente.Db).Handle(new ScadiRichiesteCommand { Istante = InizioSlot }));
            Assert.Equal(richiesta.Id, Assert.Single(risultati.SelectMany(e => e.Richieste)).Id);
            Assert.Equal(0, await servizio.Query(new ContaRichiesteInAttesaQuery()));
            var avviso = Assert.Single(ambiente.Db.Avvisi);
            Assert.Equal(InizioSlot, avviso.Data);
            Assert.Equal(ambiente.Richiedente.Dipendente.Id, avviso.CapogruppoId);
            Assert.StartsWith("Richiesta scaduta", avviso.Titolo);
            var scadute = await servizio.Query(new RichiesteRicevuteQuery
            {
                CapogruppoId = ambiente.Persona.Id,
                Istante = InizioSlot,
                Stato = StatoRichiesta.Scaduta
            });
            Assert.Equal(richiesta.Id, Assert.Single(scadute.Righe).Id);
        }

        [Fact]
        public async Task La_doppia_assegnazione_non_lascia_avvisi()
        {
            using var ambiente = new Ambiente();
            var richiesta = await Crea(ambiente);
            await AggiungiTurnoConfermato(ambiente, SlotRichiesto);
            await Assert.ThrowsAsync<OperazioneNonConsentitaException>(() => Accetta(ambiente, richiesta.Id, ambiente.Supervisore.Id));
            Assert.Empty(ambiente.Db.Avvisi);
            Assert.Equal(StatoRichiesta.InAttesa, ambiente.Db.Richieste.Single().Stato);
            var elenco = await ServiziDiTest.Richieste(ambiente.Db).Query(new RichiesteRicevuteQuery
            {
                CapogruppoId = ambiente.Persona.Id,
                Istante = PrimaDelloSlot
            });
            Assert.True(Assert.Single(elenco.Righe).TurnoSovrapposto);
        }

        [Theory]
        [InlineData(GiorniRichieste.Oggi, 1)]
        [InlineData(GiorniRichieste.Prossimi7, 2)]
        [InlineData(GiorniRichieste.Prossimi31, 3)]
        [InlineData(GiorniRichieste.Tutti, 5)]
        public async Task Elenco_filtra_giorni_persona_team_e_destinatario_ed_esclude_gli_stati_non_visibili(
            GiorniRichieste giorni, int attese)
        {
            using var ambiente = new Ambiente();
            foreach (var scarto in new[] { -1, 0, 6, 30, 31 })
                ambiente.Db.Richieste.Add(new Richiesta
                {
                    Dipendente = ambiente.Persona, Barca = ambiente.Barca, Data = DataRichiesta.AddDays(scarto),
                    Slot = SlotRichiesto, TeamRichiedente = ambiente.TeamRichiedente, Destinatario = ambiente.Destinatario,
                    TeamRichiedenteNomeStorico = ambiente.TeamRichiedente.Nome, Stato = StatoRichiesta.InAttesa
                });
            foreach (var stato in new[] { StatoRichiesta.Ritirata, StatoRichiesta.Annullata, StatoRichiesta.Rifiutata })
                ambiente.Db.Richieste.Add(new Richiesta
                {
                    Dipendente = ambiente.Persona, Barca = ambiente.Barca, Data = DataRichiesta, Slot = SlotRichiesto,
                    TeamRichiedente = ambiente.TeamRichiedente, Destinatario = ambiente.Destinatario,
                    TeamRichiedenteNomeStorico = ambiente.TeamRichiedente.Nome, Stato = stato
                });
            await ambiente.Db.SaveChangesAsync();
            var servizio = ServiziDiTest.Richieste(ambiente.Db);
            RichiesteRicevuteQuery Criterio(Action<RichiesteRicevuteQuery> modifica = null)
            {
                var criterio = new RichiesteRicevuteQuery
                {
                    Istante = PrimaDelloSlot,
                    Giorni = giorni,
                    Persona = "marco bruno",
                    TeamRichiedente = ambiente.TeamRichiedente.Id,
                    TeamPersona = ambiente.TeamDestinatario.Id,
                    Destinatario = ambiente.Destinatario.Id
                };
                modifica?.Invoke(criterio);
                return criterio;
            }
            var elenco = await servizio.Query(Criterio());
            Assert.Equal(attese, elenco.Righe.Count);
            Assert.Equal(elenco.Righe.Select(r => r.Data).Order(), elenco.Righe.Select(r => r.Data));
            Assert.Equal(2, elenco.Contatori.Count);
            Assert.Single((await servizio.Query(Criterio(q => q.Stato = StatoRichiesta.Rifiutata))).Righe);
            Assert.Empty((await servizio.Query(Criterio(q => q.Persona = "Mario"))).Righe);
            Assert.Empty((await servizio.Query(Criterio(q => q.TeamRichiedente = ambiente.AltroTeamRichiedente.Id))).Righe);
            Assert.Empty((await servizio.Query(Criterio(q => q.Destinatario = ambiente.AltroCapogruppo.Id))).Righe);
            Assert.Empty((await servizio.Query(Criterio(q => q.CapogruppoId = ambiente.AltroCapogruppo.Dipendente.Id))).Righe);
            Assert.Equal(attese, (await servizio.Query(Criterio(q => q.CapogruppoId = ambiente.Persona.Id))).Righe.Count);
        }
    }
}
