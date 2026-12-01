using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using PortPlanner.Services.GestioneTeam;

namespace PortPlanner.Web.Infrastructure
{
    // Conserva in memoria gli snapshot brevi e monouso associati ai toast della Gestione team.
    public class TeamUndoStore
    {
        public const int DurataToastMillisecondi = 6000;
        public const int DurataTokenMillisecondi = 8000;
        private readonly object _gate = new();
        private readonly Dictionary<string, Voce> _voci = new();
        private readonly Func<DateTimeOffset> _adesso;

        public TeamUndoStore() : this(() => DateTimeOffset.UtcNow)
        {
        }

        public TeamUndoStore(Func<DateTimeOffset> adesso)
        {
            _adesso = adesso;
        }

        public bool ProvaRegistra(Guid supervisoreId, TeamUndoSnapshot snapshot, out string token)
        {
            token = null;
            if (snapshot == null || snapshot.TeamId == Guid.Empty)
                return false;

            lock (_gate)
            {
                RimuoviScaduti();
                var chiavi = snapshot.ChiaviConcorrenza.Where(id => id != Guid.Empty).ToHashSet();
                foreach (var voce in _voci.Where(p => p.Value.Chiavi.Overlaps(chiavi)).Select(p => p.Key).ToList())
                    _voci.Remove(voce);

                if (supervisoreId == Guid.Empty)
                    return false;

                var casuale = RandomNumberGenerator.GetBytes(32);
                token = Convert.ToBase64String(casuale).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                _voci[Hash(token)] = new Voce
                {
                    SupervisoreId = supervisoreId,
                    Snapshot = snapshot,
                    Chiavi = chiavi,
                    ScadeIl = _adesso().AddMilliseconds(DurataTokenMillisecondi)
                };
                return true;
            }
        }

        public int MillisecondiRimanenti(string token, Guid supervisoreId)
        {
            if (string.IsNullOrWhiteSpace(token))
                return 0;

            lock (_gate)
            {
                if (!_voci.TryGetValue(Hash(token), out var voce) || voce.SupervisoreId != supervisoreId || voce.InUso)
                    return 0;

                return Math.Max(0, (int)(voce.ScadeIl - _adesso()).TotalMilliseconds);
            }
        }

        public bool ProvaAcquisisci(string token, Guid supervisoreId, out TeamUndoLease lease)
        {
            lease = null;
            if (string.IsNullOrWhiteSpace(token) || supervisoreId == Guid.Empty)
                return false;

            lock (_gate)
            {
                var chiave = Hash(token);
                if (!_voci.TryGetValue(chiave, out var voce))
                    return false;
                if (voce.ScadeIl <= _adesso())
                {
                    _voci.Remove(chiave);
                    return false;
                }
                if (voce.SupervisoreId != supervisoreId || voce.InUso)
                    return false;

                voce.InUso = true;
                lease = new TeamUndoLease(chiave, voce.Snapshot);
                return true;
            }
        }

        public void Completa(TeamUndoLease lease)
        {
            if (lease == null) return;
            lock (_gate)
            {
                if (_voci.Remove(lease.Chiave, out var voce))
                {
                    foreach (var altra in _voci.Where(p => p.Value.Chiavi.Overlaps(voce.Chiavi)).Select(p => p.Key).ToList())
                        _voci.Remove(altra);
                }
            }
        }

        public void Rilascia(TeamUndoLease lease)
        {
            if (lease == null) return;
            lock (_gate)
                if (_voci.TryGetValue(lease.Chiave, out var voce))
                    voce.InUso = false;
        }

        private void RimuoviScaduti()
        {
            var adesso = _adesso();
            foreach (var chiave in _voci.Where(p => p.Value.ScadeIl <= adesso).Select(p => p.Key).ToList())
                _voci.Remove(chiave);
        }

        private static string Hash(string token) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

        private sealed class Voce
        {
            public Guid SupervisoreId { get; set; }
            public TeamUndoSnapshot Snapshot { get; set; }
            public HashSet<Guid> Chiavi { get; set; }
            public DateTimeOffset ScadeIl { get; set; }
            public bool InUso { get; set; }
        }
    }

    public sealed class TeamUndoLease
    {
        internal TeamUndoLease(string chiave, TeamUndoSnapshot snapshot)
        {
            Chiave = chiave;
            Snapshot = snapshot;
        }

        internal string Chiave { get; }
        public TeamUndoSnapshot Snapshot { get; }
    }
}
