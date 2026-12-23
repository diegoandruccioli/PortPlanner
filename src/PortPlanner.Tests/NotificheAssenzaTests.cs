using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;
using PortPlanner.Services;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Shared;
using PortPlanner.Services.Notifiche;

namespace PortPlanner.Tests
{
    // Caratterizzazione di titolo, dettaglio, link e data delle notifiche create dal servizio Assenze.
    public class NotificheAssenzaTests
    {
        private static readonly DateOnly Oggi = ContestoDiTest.Oggi;
        private static readonly DateTimeOffset Istante = new(2026, 11, 17, 9, 15, 0, TimeSpan.FromHours(1));

        private static async Task<(AssenzeService Servizio, Dipendente Dipendente, Guid SupervisoreId, AssenzaDTO Richiesta)>
            Prepara(PortPlannerDbContext contesto, TipoAssenza tipo)
        {
            var dipendente = contesto.Dipendenti.Include(d => d.Utente).First();
            var supervisoreId = contesto.Utenti.Single(u => u.IsSupervisore).Id;
            var servizio = ServiziDiTest.Assenze(contesto);
            var richiesta = await servizio.Handle(new RichiediAssenzaCommand
            {
                DipendenteId = dipendente.Id,
                Tipo = tipo,
                Dal = Oggi.AddDays(10),
                Al = Oggi.AddDays(12),
                RichiedenteId = dipendente.UtenteId,
                Istante = Istante
            });
            return (servizio, dipendente, supervisoreId, richiesta);
        }

        private static string Periodo(DateOnly dal, DateOnly al) =>
            $"{dal:dd/MM/yyyy} – {al:dd/MM/yyyy}";

        [Theory]
        [InlineData(TipoAssenza.Ferie, TipoNotifica.FerieApprovate, "Ferie approvate")]
        [InlineData(TipoAssenza.Permesso, TipoNotifica.PermessoApprovato, "Permesso approvato")]
        public async Task Approva_crea_notifica_con_tipo_titolo_dettaglio_link_e_data(
            TipoAssenza tipo, TipoNotifica atteso, string titolo)
        {
            using var contesto = ContestoDiTest.ConSeed();
            var (servizio, dipendente, supervisoreId, richiesta) = await Prepara(contesto, tipo);

            await servizio.Handle(new ApprovaAssenzaCommand
            {
                AssenzaId = richiesta.Id,
                DecisoreId = supervisoreId,
                Istante = Istante.AddHours(2)
            });

            var notifica = await contesto.Notifiche.SingleAsync(n => n.DipendenteId == dipendente.Id && n.Tipo == atteso);
            Assert.Equal(titolo, notifica.Titolo);
            Assert.Equal(Periodo(Oggi.AddDays(10), Oggi.AddDays(12)), notifica.Dettaglio);
            Assert.Equal("/Dipendente/Turni", notifica.Link);
            Assert.Equal(Istante.AddHours(2), notifica.Data);
            Assert.False(notifica.Letto);
        }

        [Theory]
        [InlineData(TipoAssenza.Ferie, TipoNotifica.FerieRifiutate, "Ferie rifiutate")]
        [InlineData(TipoAssenza.Permesso, TipoNotifica.PermessoRifiutato, "Permesso rifiutato")]
        public async Task Rifiuta_senza_motivo_crea_notifica_con_solo_il_periodo(
            TipoAssenza tipo, TipoNotifica atteso, string titolo)
        {
            using var contesto = ContestoDiTest.ConSeed();
            var (servizio, dipendente, supervisoreId, richiesta) = await Prepara(contesto, tipo);

            await servizio.Handle(new RifiutaAssenzaCommand
            {
                AssenzaId = richiesta.Id,
                DecisoreId = supervisoreId,
                MotivoRifiuto = "   ",
                Istante = Istante.AddHours(2)
            });

            var notifica = await contesto.Notifiche.SingleAsync(n => n.DipendenteId == dipendente.Id && n.Tipo == atteso);
            Assert.Equal(titolo, notifica.Titolo);
            Assert.Equal(Periodo(Oggi.AddDays(10), Oggi.AddDays(12)), notifica.Dettaglio);
            Assert.Equal("/Dipendente/Turni", notifica.Link);
            Assert.Equal(Istante.AddHours(2), notifica.Data);
        }

        [Theory]
        [InlineData(TipoAssenza.Ferie, TipoNotifica.FerieRifiutate, "Ferie rifiutate")]
        [InlineData(TipoAssenza.Permesso, TipoNotifica.PermessoRifiutato, "Permesso rifiutato")]
        public async Task Rifiuta_con_motivo_lo_accoda_al_periodo_ripulito_dagli_spazi(
            TipoAssenza tipo, TipoNotifica atteso, string titolo)
        {
            using var contesto = ContestoDiTest.ConSeed();
            var (servizio, dipendente, supervisoreId, richiesta) = await Prepara(contesto, tipo);

            await servizio.Handle(new RifiutaAssenzaCommand
            {
                AssenzaId = richiesta.Id,
                DecisoreId = supervisoreId,
                MotivoRifiuto = "  Troppi assenti  ",
                Istante = Istante.AddHours(2)
            });

            var notifica = await contesto.Notifiche.SingleAsync(n => n.DipendenteId == dipendente.Id && n.Tipo == atteso);
            Assert.Equal(titolo, notifica.Titolo);
            Assert.Equal($"{Periodo(Oggi.AddDays(10), Oggi.AddDays(12))} · Troppi assenti", notifica.Dettaglio);
            Assert.Equal("/Dipendente/Turni", notifica.Link);
            Assert.Equal(Istante.AddHours(2), notifica.Data);
        }

        [Fact]
        public async Task Rifiuta_con_motivo_lungo_tronca_il_dettaglio_a_500_caratteri()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var (servizio, dipendente, supervisoreId, richiesta) = await Prepara(contesto, TipoAssenza.Ferie);

            await servizio.Handle(new RifiutaAssenzaCommand
            {
                AssenzaId = richiesta.Id,
                DecisoreId = supervisoreId,
                MotivoRifiuto = new string('m', 700),
                Istante = Istante.AddHours(2)
            });

            var notifica = await contesto.Notifiche.SingleAsync(n =>
                n.DipendenteId == dipendente.Id && n.Tipo == TipoNotifica.FerieRifiutate);
            var completo = $"{Periodo(Oggi.AddDays(10), Oggi.AddDays(12))} · {new string('m', 700)}";
            Assert.Equal(500, notifica.Dettaglio.Length);
            Assert.Equal(completo[..500], notifica.Dettaglio);
        }

        [Fact]
        public async Task RegistraMalattia_crea_notifica_con_titolo_dettaglio_link_e_data()
        {
            using var contesto = ContestoDiTest.ConSeed();
            var dipendente = contesto.Dipendenti.First();
            var supervisoreId = contesto.Utenti.Single(u => u.IsSupervisore).Id;

            await ServiziDiTest.Assenze(contesto).Handle(new RegistraMalattiaCommand
            {
                DipendenteId = dipendente.Id,
                Dal = Oggi.AddDays(2),
                Al = Oggi.AddDays(2),
                DecisoreId = supervisoreId,
                Istante = Istante.AddHours(2)
            });

            var notifica = await contesto.Notifiche.SingleAsync(n =>
                n.DipendenteId == dipendente.Id && n.Tipo == TipoNotifica.MalattiaRegistrata);
            Assert.Equal("Malattia registrata", notifica.Titolo);
            Assert.Equal($"{Oggi.AddDays(2):dd/MM/yyyy}", notifica.Dettaglio);
            Assert.Equal("/Dipendente/Turni", notifica.Link);
            Assert.Equal(Istante.AddHours(2), notifica.Data);
        }
    }
}
