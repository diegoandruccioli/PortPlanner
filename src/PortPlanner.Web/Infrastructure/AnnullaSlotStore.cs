using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using PortPlanner.Services.Pianificazione;

namespace PortPlanner.Web.Infrastructure
{
    // Quello che serve all'"Annulla" della 2.1 del capogruppo resta qui: il browser riceve solo un gettone,
    // che vale una volta, per poco tempo e solo per chi ha fatto l'operazione.
    public class AnnullaSlotStore
    {
        // Il toast dura 6 secondi e compare dopo il ricaricamento della pagina.
        public static readonly TimeSpan Durata = TimeSpan.FromSeconds(10);

        private readonly object _gate = new();
        private readonly Dictionary<string, (Guid UtenteId, AnnullaPersonaCommand Comando, DateTimeOffset ScadeIl)> _voci = new();
        private readonly Func<DateTimeOffset> _adesso;

        public AnnullaSlotStore() : this(() => DateTimeOffset.UtcNow)
        {
        }

        public AnnullaSlotStore(Func<DateTimeOffset> adesso)
        {
            _adesso = adesso;
        }

        public string Registra(Guid utenteId, AnnullaPersonaCommand comando)
        {
            var gettone = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

            lock (_gate)
            {
                foreach (var scaduta in _voci.Where(v => v.Value.ScadeIl <= _adesso()).Select(v => v.Key).ToList())
                    _voci.Remove(scaduta);

                _voci[gettone] = (utenteId, comando, _adesso() + Durata);
            }

            return gettone;
        }

        // Restituisce il comando e lo toglie. Null se il gettone non esiste, è scaduto o è di un altro utente.
        public AnnullaPersonaCommand Prendi(string gettone, Guid utenteId)
        {
            if (string.IsNullOrEmpty(gettone))
                return null;

            lock (_gate)
            {
                if (!_voci.TryGetValue(gettone, out var voce) || voce.UtenteId != utenteId || voce.ScadeIl <= _adesso())
                    return null;

                _voci.Remove(gettone);
                return voce.Comando;
            }
        }
    }
}
