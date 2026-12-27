using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using PortPlanner.Web.Infrastructure;
using PortPlanner.Services.Anagrafica;
using PortPlanner.Services.Assenze;
using PortPlanner.Services.Turni;
using PortPlanner.Services.Validazione;
using PortPlanner.Services.Shared;
using PortPlanner.Infrastructure;

namespace PortPlanner.Web.Areas.Supervisore
{
    public class RigaOreViewModel
    {
        public DipendenteElencoDTO Persona { get; set; }
        public RiepilogoOreDTO Ore { get; set; }
    }

    public class RiepilogoIndividualeOreViewModel
    {
        public string NomeCompleto { get; set; }
        public TipoContratto Contratto { get; set; }
        public DateOnly Lunedi { get; set; }
        public DateOnly Domenica { get; set; }
        public DateOnly DataRiferimento { get; set; }
        public RiepilogoOreDTO Ore { get; set; }
        public IReadOnlyList<TurnoRiepilogoOreDTO> Turni { get; set; }

        public IReadOnlyList<TurnoRiepilogoOreDTO> TurniSettimana => Turni.Where(t => t.Data >= Lunedi && t.Data <= Domenica).ToArray();
        public IReadOnlyList<TurnoRiepilogoOreDTO> TurniMese => Turni.Where(t => t.Data.Year == DataRiferimento.Year && t.Data.Month == DataRiferimento.Month).ToArray();
        public IReadOnlyList<TurnoRiepilogoOreDTO> TurniAnno => Turni.Where(t => t.Data.Year == DataRiferimento.Year).ToArray();
        public static int Giornate(IReadOnlyList<TurnoRiepilogoOreDTO> turni) =>
            turni.Where(t => t.Stato != StatoTurnoRiepilogo.NonSvolto).Select(t => t.Data).Distinct().Count();
    }

    public class OreIndexViewModel : PagingViewModel
    {
        public OreIndexViewModel()
        {
            OrderBy = nameof(DipendenteElencoDTO.Cognome);
            OrderByDescending = false;
            Righe = Array.Empty<RigaOreViewModel>();
        }

        public string Ricerca { get; set; }
        public TipoContratto? TipoContratto { get; set; }
        public bool ViciniAlLimite { get; set; }
        // Stringa "yyyy-MM-dd": un DateOnly nell'indirizzo uscirebbe nel formato MM/dd/yyyy.
        public string Settimana { get; set; }
        [IgnoreUnbind]
        public Guid? Lavoratore { get; set; }
        [IgnoreUnbind]
        public DateOnly Lunedi { get; set; }
        [IgnoreUnbind]
        public DateOnly Domenica { get; set; }
        [IgnoreUnbind]
        public DateOnly DataRiferimento { get; set; }
        public IReadOnlyList<RigaOreViewModel> Righe { get; set; }
        public IReadOnlyDictionary<DateOnly, List<AssenzaDelGiornoDTO>> Assenze { get; set; }

        public static DateOnly UltimaDomenica { get; } =
            DateOnly.MaxValue.InizioSettimana().AddDays(-1);

        [IgnoreUnbind]
        public RiepilogoIndividualeOreViewModel Riepilogo { get; set; }

        public ElencoDipendentiQuery ToElencoDipendentiQuery(DateOnly oggi, IReadOnlyCollection<Guid> ids)
        {
            // I valori arrivano dall'indirizzo: quelli non ammessi tornano al predefinito.
            if (!UtentiIndexViewModel.Ordinamenti.Contains(OrderBy))
                OrderBy = nameof(DipendenteElencoDTO.Cognome);
            if (Page <= 0)
                Page = 1;
            if (PageSize <= 0)
                PageSize = 25;

            return new ElencoDipendentiQuery
            {
                Ricerca = Ricerca,
                TipoContratto = TipoContratto,
                DipendenteIds = ids,
                Paging = new Paging
                {
                    OrderBy = OrderBy,
                    OrderByDescending = OrderByDescending,
                    Page = Page,
                    PageSize = PageSize
                },
                Oggi = oggi
            };
        }

        public void SetSettimana(DateOnly data, DateOnly oggi)
        {
            Lunedi = data.InizioSettimana();
            Domenica = Lunedi.AddDays(6);
            DataRiferimento = oggi >= Lunedi && oggi <= Domenica ? oggi : Lunedi;
            Settimana = Lunedi.PerIndirizzo();
        }

        public AssenzeDelPeriodoQuery ToAssenzeDelPeriodoQuery() => new()
        {
            Dal = Lunedi,
            Al = Domenica
        };

        public RiepilogoOreQuery ToRiepilogoOreQuery(Guid dipendenteId, DateTimeOffset istante, bool includiSettimaneDelMese = false) => new()
        {
            DipendenteId = dipendenteId,
            Data = DataRiferimento,
            Istante = istante,
            IncludiSettimaneDelMese = includiSettimaneDelMese
        };

        // Un solo intervallo copre l'anno e la settimana di riferimento, che può uscire dall'anno.
        public TurniRiepilogoOreQuery ToTurniRiepilogoOreQuery(Guid dipendenteId, DateTimeOffset istante)
        {
            var inizioAnno = new DateOnly(DataRiferimento.Year, 1, 1);
            var fineAnno = new DateOnly(DataRiferimento.Year, 12, 31);

            return new TurniRiepilogoOreQuery
            {
                DipendenteId = dipendenteId,
                Dal = Lunedi < inizioAnno ? Lunedi : inizioAnno,
                Al = Domenica > fineAnno ? Domenica : fineAnno,
                Istante = istante
            };
        }

        public void SetElenco(ElencoDipendentiDTO elenco, IReadOnlyList<RigaOreViewModel> righe,
            IReadOnlyDictionary<DateOnly, List<AssenzaDelGiornoDTO>> assenze)
        {
            TotalItems = elenco.TotaleElementi;
            Righe = righe;
            Assenze = assenze;
        }

        public void SetRiepilogo(DettaglioDipendenteDTO dettaglio, RiepilogoOreDTO ore, IReadOnlyList<TurnoRiepilogoOreDTO> turni)
        {
            Riepilogo = new RiepilogoIndividualeOreViewModel
            {
                NomeCompleto = dettaglio.NomeCompleto,
                Contratto = dettaglio.TipoContratto,
                Lunedi = Lunedi,
                Domenica = Domenica,
                DataRiferimento = DataRiferimento,
                Ore = ore,
                Turni = turni
            };
        }

        // SG4MVC restituisce Task.FromResult: GetResult non blocca.
        public override IActionResult GetRoute() => MVC.Supervisore.Ore.Index(this).GetAwaiter().GetResult();
    }
}
