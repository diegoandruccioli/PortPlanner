using System.ComponentModel.DataAnnotations;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Validazione;

namespace PortPlanner.Web.Areas
{
    // La scheda del lavoratore, per il supervisore e per il capogruppo.
    public class DettaglioUtenteViewModel
    {
        public DettaglioDipendenteDTO Dipendente { get; set; }

        [Display(Name = "Sola lettura")]
        public bool SolaLettura { get; set; }

        public TurniLavoratoreDTO Turni { get; set; }
        public RiepilogoVincoliDTO Vincoli { get; set; }
        public RiepilogoOreDTO Ore { get; set; }

        // Solo per il supervisore.
        public AnteprimaCambioContrattoDTO CambioContratto { get; set; }

        // Solo per il capogruppo.
        [Display(Name = "Ore lavorate nell'anno")]
        public int? OreSvolteAnno { get; set; }

        // Solo per il capogruppo.
        public AssenzeDipendenteDTO Assenze { get; set; }

        public DisponibilitaLavoratoreViewModel Disponibilita { get; set; }

        public void SetDipendente(DettaglioDipendenteDTO dipendente) => Dipendente = dipendente;

        public void SetTurni(TurniLavoratoreDTO turni) => Turni = turni;

        public void SetVincoli(RiepilogoVincoliDTO vincoli) => Vincoli = vincoli;

        public void SetOre(RiepilogoOreDTO ore) => Ore = ore;

        public void SetCambioContratto(AnteprimaCambioContrattoDTO cambio) => CambioContratto = cambio;

        public void SetOreSvolteAnno(int ore) => OreSvolteAnno = ore;

        public void SetAssenze(AssenzeDipendenteDTO assenze) => Assenze = assenze;

        public void SetDisponibilita(DisponibilitaLavoratoreViewModel disponibilita) => Disponibilita = disponibilita;
    }
}
