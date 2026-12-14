using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PortPlanner.Domain;

namespace PortPlanner.Services.Assenze
{
    // Intervallo inclusivo per cercare i turni assegnati a una persona.
    public class TurniCoinvoltiAssenzaQuery
    {
        public Guid DipendenteId { get; set; }
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }
    }

    // Query per le assenze personali raggruppate per stato.
    public class AssenzeDipendenteQuery
    {
        public Guid DipendenteId { get; set; }
    }

    // Riga di un'assenza mostrata nel profilo del dipendente.
    public class AssenzaDipendenteDTO
    {
        public Guid Id { get; set; }
        public TipoAssenza Tipo { get; set; }
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }
        public string Motivo { get; set; }
        public StatoAssenza Stato { get; set; }
        public string Periodo => new AssenzaDelGiornoDTO { Dal = Dal, Al = Al }.Periodo;
    }

    // Elenco delle assenze del dipendente suddiviso nei tre stati visibili.
    public class AssenzeDipendenteDTO
    {
        public List<AssenzaDipendenteDTO> InAttesa { get; set; } = new();
        public List<AssenzaDipendenteDTO> Approvate { get; set; } = new();
        public List<AssenzaDipendenteDTO> Rifiutate { get; set; } = new();
    }

    // Intervallo inclusivo per individuare i team con capogruppo assente.
    public class CapogruppiAssentiQuery
    {
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }
    }

    public class CapogruppoAssenteDTO
    {
        public Guid TeamId { get; set; }
        public string TeamNome { get; set; }
        public Guid CapogruppoId { get; set; }
        public DateOnly Data { get; set; }

        // Il sito dove il team lavora quel giorno: con più siti nello stesso giorno c'è una riga per sito.
        public Guid SitoId { get; set; }
    }

    // Chi è assente in un giorno: contano solo le assenze approvate.
    public class AssenzeDelGiornoQuery
    {
        public DateOnly Data { get; set; }
        public IReadOnlyCollection<Guid> Dipendenti { get; set; }
    }

    // Come AssenzeDelGiornoQuery, per tutti i giorni di un periodo con una sola lettura.
    public class AssenzeDelPeriodoQuery
    {
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }
    }

    public class AssenzaDelGiornoDTO
    {
        public Guid DipendenteId { get; set; }
        public TipoAssenza Tipo { get; set; }
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }

        // Il periodo come si legge nelle schermate: "18 nov", "18 – 20 nov" o "29 nov – 2 dic".
        public string Periodo
        {
            get
            {
                var italiano = CultureInfo.GetCultureInfo("it-IT");
                var fine = Al.ToString("d MMM", italiano);
                if (Dal == Al)
                    return fine;

                var stessoMese = Dal.Month == Al.Month && Dal.Year == Al.Year;

                return $"{Dal.ToString(stessoMese ? "%d" : "d MMM", italiano)} – {fine}";
            }
        }
    }

    // Query per il calendario mensile delle assenze approvate del supervisore.
    public class CalendarioAssenzeMeseQuery
    {
        public int Anno { get; set; }
        public int Mese { get; set; }
    }

    // Riga di una persona nel calendario mensile delle assenze.
    public class RigaCalendarioAssenzaDTO
    {
        public Guid DipendenteId { get; set; }
        public string Nome { get; set; } = string.Empty;
        public List<AssenzaDelGiornoDTO> Assenze { get; set; } = new();
    }

    // Risultato del calendario mensile delle assenze approvate.
    public class CalendarioAssenzeMeseDTO
    {
        public int Anno { get; set; }
        public int Mese { get; set; }
        public int NumeroGiorni { get; set; }
        public List<RigaCalendarioAssenzaDTO> Persone { get; set; } = new();
    }

    // Query per le richieste di assenza in attesa di decisione.
    public class RichiesteAssenzaInAttesaQuery
    {
        public DateTimeOffset Istante { get; set; }
    }

    // Card di una richiesta di assenza in attesa.
    public class RichiestaAssenzaInAttesaDTO
    {
        public Guid Id { get; set; }
        public Guid DipendenteId { get; set; }
        public string NomeDipendente { get; set; } = string.Empty;
        public TipoAssenza Tipo { get; set; }
        public DateOnly Dal { get; set; }
        public DateOnly Al { get; set; }
        public string Periodo => new AssenzaDelGiornoDTO { Dal = Dal, Al = Al }.Periodo;
        public string Motivo { get; set; }
        public bool IsCapogruppo { get; set; }
        public string NomeTeamCapogruppo { get; set; }
        public List<TurnoCoinvoltoAssenzaDTO> TurniCoinvolti { get; set; } = new();
    }

    public partial class AssenzeService
    {
        // Restituisce solo le assenze della persona richiesta, ordinate per data e raggruppate per stato.
        public async Task<AssenzeDipendenteDTO> Query(AssenzeDipendenteQuery qry)
        {
            var assenze = await _dbContext.Assenze
                .AsNoTracking()
                .Where(a => a.DipendenteId == qry.DipendenteId)
                .OrderBy(a => a.Dal)
                .ThenBy(a => a.Al)
                .Select(a => new AssenzaDipendenteDTO
                {
                    Id = a.Id,
                    Tipo = a.Tipo,
                    Dal = a.Dal,
                    Al = a.Al,
                    Motivo = a.Motivo,
                    Stato = a.Stato
                })
                .ToListAsync();

            return new AssenzeDipendenteDTO
            {
                InAttesa = assenze.Where(a => a.Stato == StatoAssenza.InAttesa).ToList(),
                Approvate = assenze.Where(a => a.Stato == StatoAssenza.Approvata).ToList(),
                Rifiutate = assenze.Where(a => a.Stato == StatoAssenza.Rifiutata).ToList()
            };
        }

        // Una sola assenza per persona. La malattia può stare sopra ferie o permesso, e in quel caso vale lei.
        public async Task<List<AssenzaDelGiornoDTO>> Query(AssenzeDelGiornoQuery qry)
        {
            var query = _dbContext.Assenze
                .AsNoTracking()
                .Where(a => a.Stato == StatoAssenza.Approvata && a.Dal <= qry.Data && a.Al >= qry.Data);
            if (qry.Dipendenti != null)
                query = query.Where(a => qry.Dipendenti.Contains(a.DipendenteId));

            var assenze = await query
                .Select(a => new AssenzaDelGiornoDTO { DipendenteId = a.DipendenteId, Tipo = a.Tipo, Dal = a.Dal, Al = a.Al })
                .ToListAsync();

            return UnaPerPersona(assenze);
        }

        // Una voce per ogni giorno del periodo, anche se vuota.
        public async Task<Dictionary<DateOnly, List<AssenzaDelGiornoDTO>>> Query(AssenzeDelPeriodoQuery qry)
        {
            var assenze = await _dbContext.Assenze
                .AsNoTracking()
                .Where(a => a.Stato == StatoAssenza.Approvata && a.Dal <= qry.Al && a.Al >= qry.Dal)
                .Select(a => new AssenzaDelGiornoDTO { DipendenteId = a.DipendenteId, Tipo = a.Tipo, Dal = a.Dal, Al = a.Al })
                .ToListAsync();

            return Enumerable.Range(0, qry.Al.DayNumber - qry.Dal.DayNumber + 1)
                .Select(i => qry.Dal.AddDays(i))
                .ToDictionary(giorno => giorno,
                    giorno => UnaPerPersona(assenze.Where(a => a.Dal <= giorno && a.Al >= giorno)));
        }

        // Restituisce le righe del calendario del mese con le sole assenze approvate.
        public async Task<CalendarioAssenzeMeseDTO> Query(CalendarioAssenzeMeseQuery qry)
        {
            var inizio = new DateOnly(qry.Anno, qry.Mese, 1);
            var numeroGiorni = DateTime.DaysInMonth(qry.Anno, qry.Mese);
            var fine = new DateOnly(qry.Anno, qry.Mese, numeroGiorni);

            var dipendenti = await _dbContext.Dipendenti
                .AsNoTracking()
                .Include(d => d.Utente)
                .OrderBy(d => d.Utente.Nome)
                .Select(d => new { d.Id, d.Utente.Nome })
                .ToListAsync();

            var assenze = await _dbContext.Assenze
                .AsNoTracking()
                .Where(a => a.Stato == StatoAssenza.Approvata && a.Dal <= fine && a.Al >= inizio)
                .Select(a => new AssenzaDelGiornoDTO
                {
                    DipendenteId = a.DipendenteId,
                    Tipo = a.Tipo,
                    Dal = a.Dal,
                    Al = a.Al
                })
                .ToListAsync();

            var perPersona = assenze.GroupBy(a => a.DipendenteId)
                .ToDictionary(g => g.Key, g => g.ToList());

            return new CalendarioAssenzeMeseDTO
            {
                Anno = qry.Anno,
                Mese = qry.Mese,
                NumeroGiorni = numeroGiorni,
                Persone = dipendenti.Select(d => new RigaCalendarioAssenzaDTO
                {
                    DipendenteId = d.Id,
                    Nome = d.Nome,
                    Assenze = perPersona.TryGetValue(d.Id, out var lista) ? lista : new List<AssenzaDelGiornoDTO>()
                }).ToList()
            };
        }

        // Restituisce le richieste in attesa con i turni futuri coinvolti e l'eventuale ruolo di capogruppo.
        public async Task<List<RichiestaAssenzaInAttesaDTO>> Query(RichiesteAssenzaInAttesaQuery qry)
        {
            var richieste = await _dbContext.Assenze
                .AsNoTracking()
                .Include(a => a.Dipendente)
                    .ThenInclude(d => d.Utente)
                .Where(a => a.Stato == StatoAssenza.InAttesa)
                .OrderBy(a => a.Dal)
                .ToListAsync();

            var teamCapogruppo = await _dbContext.Team
                .AsNoTracking()
                .Where(t => t.DataArchiviazione == null && t.CapogruppoId != null)
                .ToDictionaryAsync(t => t.CapogruppoId!.Value, t => t.Nome);

            var risultato = new List<RichiestaAssenzaInAttesaDTO>();
            foreach (var r in richieste)
            {
                var turni = await Query(new TurniCoinvoltiAssenzaQuery
                {
                    DipendenteId = r.DipendenteId,
                    Dal = r.Dal,
                    Al = r.Al
                });
                var isCapogruppo = teamCapogruppo.TryGetValue(r.DipendenteId, out var nomeTeam);
                risultato.Add(new RichiestaAssenzaInAttesaDTO
                {
                    Id = r.Id,
                    DipendenteId = r.DipendenteId,
                    NomeDipendente = r.Dipendente.Utente.Nome,
                    Tipo = r.Tipo,
                    Dal = r.Dal,
                    Al = r.Al,
                    Motivo = r.Motivo,
                    IsCapogruppo = isCapogruppo,
                    NomeTeamCapogruppo = nomeTeam,
                    TurniCoinvolti = turni
                });
            }
            return risultato;
        }

        // Se lo stesso giorno ne ha più di una vince la malattia, poi quella che finisce più tardi.
        private static List<AssenzaDelGiornoDTO> UnaPerPersona(IEnumerable<AssenzaDelGiornoDTO> assenze) =>
            assenze
                .GroupBy(a => a.DipendenteId)
                .Select(g => g.OrderByDescending(a => a.Tipo == TipoAssenza.Malattia).ThenByDescending(a => a.Al).First())
                .ToList();

        // Restituisce gli incarichi della persona nel periodo, compresi quelli passati ma svolti.
        public async Task<List<TurnoCoinvoltoAssenzaDTO>> Query(TurniCoinvoltiAssenzaQuery qry)
        {
            VerificaPeriodo(qry.Dal, qry.Al);
            var turni = await TurniDellaPersona(qry.DipendenteId, qry.Dal, qry.Al)
                .OrderBy(t => t.AssegnazioneTeam.Data)
                .ThenBy(t => t.AssegnazioneTeam.Slot)
                .ToListAsync();

            return turni.Select(InTurnoDTO).ToList();
        }

        // Restituisce un team, un sito e un giorno se il capogruppo ha un'assenza approvata e il team è assegnato.
        public async Task<List<CapogruppoAssenteDTO>> Query(CapogruppiAssentiQuery qry)
        {
            VerificaPeriodo(qry.Dal, qry.Al);

            var turniTeam = await _dbContext.AssegnazioniTeam
                .AsNoTracking()
                .Where(a => a.Data >= qry.Dal && a.Data <= qry.Al && a.Team.DataArchiviazione == null)
                .Select(a => new
                {
                    a.TeamId,
                    TeamNome = a.Team.Nome,
                    a.Team.CapogruppoId,
                    a.Data,
                    a.Barca.SitoId
                })
                .Distinct()
                .ToListAsync();

            var assenzeApprovate = await _dbContext.Assenze
                .AsNoTracking()
                .Where(a => a.Stato == StatoAssenza.Approvata
                    && a.Dal <= qry.Al
                    && a.Al >= qry.Dal)
                .Select(a => new
                {
                    a.DipendenteId,
                    a.Dal,
                    a.Al
                })
                .ToListAsync();

            return turniTeam
                .Where(t => assenzeApprovate.Any(a =>
                    a.DipendenteId == t.CapogruppoId
                    && a.Dal <= t.Data
                    && a.Al >= t.Data))
                .Select(t => new CapogruppoAssenteDTO
                {
                    TeamId = t.TeamId,
                    TeamNome = t.TeamNome,
                    CapogruppoId = t.CapogruppoId.Value,
                    Data = t.Data,
                    SitoId = t.SitoId
                })
                .OrderBy(t => t.Data)
                .ThenBy(t => t.TeamId)
                .ThenBy(t => t.SitoId)
                .ToList();
        }
    }
}
