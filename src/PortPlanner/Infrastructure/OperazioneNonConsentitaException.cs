using System;

namespace PortPlanner.Infrastructure
{
    // Una regola che impedisce davvero l'operazione. Il messaggio è per l'utente.
    public class OperazioneNonConsentitaException : Exception
    {
        public OperazioneNonConsentitaException(string messaggio) : base(messaggio)
        {
        }
    }
}
