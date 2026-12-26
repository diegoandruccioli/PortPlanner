using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PortPlanner.Services.Shared
{
    // Un lavoratore del porto. Nome, cognome ed email stanno sull'Utente collegato.
    public class Dipendente
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public Guid Id { get; set; }

        public Guid UtenteId { get; set; }
        public Utente Utente { get; set; }

        public string Telefono { get; set; }

        public TipoContratto TipoContratto { get; set; }

        // 36 o 38 per chi è a contratto, vuote per chi è a chiamata.
        public int? OreSettimanali { get; set; }

        // Conserva il contratto precedente, perché il dettaglio mostra soltanto l'ultimo cambio.
        public TipoContratto? TipoContrattoPrecedente { get; set; }

        // Conserva il monte ore precedente per rendere leggibile l'ultimo cambio.
        public int? OreSettimanaliPrecedenti { get; set; }

        // Indica da quale data valgono il contratto attuale e il nuovo conteggio degli straordinari.
        public DateOnly? DataCambioContratto { get; set; }

        // Ore di straordinario già fatte prima dei turni registrati nell'app, e l'anno a cui si riferiscono:
        // il saldo conta solo per quell'anno.
        public int StraordinariPregressi { get; set; }
        public int? AnnoStraordinariPregressi { get; set; }

        public DateOnly DataInizioContratto { get; set; }

        // Se è vuota il contratto è a tempo indeterminato.
        public DateOnly? DataFineContratto { get; set; }

        // Serve per raggruppare i membri nel team, per ordinare gli elenchi e come ruolo predefinito nei turni.
        public Ruolo RuoloPrincipale { get; set; }

        // Un lavoratore sta in un solo team. Se è vuoto è senza team.
        public Guid? TeamId { get; set; }
        [InverseProperty(nameof(Team.Membri))]
        public Team Team { get; set; }

        // Gli altri ruoli che può fare, oltre a quello principale.
        public ICollection<DipendenteRuolo> Ruoli { get; set; } = new List<DipendenteRuolo>();

        public ICollection<Patente> Patenti { get; set; } = new List<Patente>();
    }

    public enum TipoContratto
    {
        // 36 o 38 ore a settimana, riposo di 11 ore, straordinari in un tetto annuo.
        AContratto = 0,

        // Un turno al giorno, preavviso di 24 ore, il lavoratore dichiara quando è disponibile.
        AChiamata = 1
    }
}
