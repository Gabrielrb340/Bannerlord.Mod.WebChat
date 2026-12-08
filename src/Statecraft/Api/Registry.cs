using System;
using System.Collections.Generic;
using System.Linq;
using Statecraft.Infrastructure;
using Statecraft.Projects;

namespace Statecraft.Api
{
    /// <summary>
    /// Shared engine of the project and event registries. Thread-safe (lock); in practice used on the main thread.
    ///
    /// Lifecycle:
    ///  - C# registrations (Register) SURVIVE between campaigns: the game does not unload DLLs, and a mod that
    ///    registers in OnGameStart will re-register the same object/type, which is accepted as an idempotent replacement.
    ///  - XML entries are reloaded at every campaign start.
    ///  - Freeze() at OnSessionLaunched: the moment every mod has run OnGameStart. Later registrations
    ///    are still accepted (with a log entry) and raise Changed, which regenerates the MCM entries.
    /// </summary>
    internal sealed class Registry<T> where T : class
    {
        internal sealed class Entry
        {
            public Entry(T item, string id, string source, bool isThirdParty, bool fromXml)
            {
                Item = item;
                Id = id;
                Source = source;
                IsThirdParty = isThirdParty;
                FromXml = fromXml;
            }

            public T Item { get; }
            public string Id { get; }
            /// <summary>Module ID (XML) or assembly name (C#) that registered it.</summary>
            public string Source { get; }
            public bool IsThirdParty { get; }
            public bool FromXml { get; }
            /// <summary>Disabled until the end of the session because a hook threw an exception.</summary>
            public string DisabledReason { get; set; }
        }

        private readonly object _gate = new object();
        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly string _kind;
        private readonly Func<T, string> _idOf;
        private readonly Func<T, ValidationReport> _validate;

        public Registry(string kind, Func<T, string> idOf, Func<T, ValidationReport> validate)
        {
            _kind = kind;
            _idOf = idOf;
            _validate = validate;
        }

        public bool IsFrozen { get; private set; }

        public event Action Changed;

        public bool Register(T item, string source, bool isThirdParty, bool fromXml, bool strict)
        {
            string id;
            try { id = _idOf(item); }
            catch (Exception ex)
            {
                ModLog.Error($"{_kind} from '{source}' rejected: could not read its Id ({ex.Message}).");
                return false;
            }

            var report = _validate(item);
            if (!report.IsAccepted(strict))
            {
                ModLog.Error($"{_kind} '{id}' from '{source}' REJECTED{(strict && report.Errors.Count == 0 ? " (strict validation)" : "")}: {report.Summary}");
                return false;
            }
            if (report.Warnings.Count > 0)
                ModLog.Warn($"{_kind} '{id}' from '{source}' accepted with warnings: {string.Join("; ", report.Warnings)}");

            bool late;
            lock (_gate)
            {
                if (_entries.TryGetValue(id, out var existing))
                {
                    var sameOrigin = existing.Source == source && existing.FromXml == fromXml && existing.Item.GetType() == item.GetType();
                    if (!sameOrigin)
                    {
                        ModLog.Error($"{_kind} '{id}' from '{source}' REJECTED: Id already registered by '{existing.Source}'. Use your mod's prefix in the Id.");
                        return false;
                    }
                    ModLog.Debug($"{_kind} '{id}' re-registered by '{source}' (replaced).");
                }
                _entries[id] = new Entry(item, id, source, isThirdParty, fromXml);
                late = IsFrozen;
            }

            if (late)
            {
                ModLog.Warn($"{_kind} '{id}' registered by '{source}' AFTER the session started. Prefer registering in OnGameStart.");
                RaiseChanged();
            }
            else
            {
                ModLog.Debug($"{_kind} '{id}' registered by '{source}'.");
            }
            return true;
        }

        public void RemoveXmlEntries()
        {
            lock (_gate)
            {
                foreach (var id in _entries.Values.Where(e => e.FromXml).Select(e => e.Id).ToList())
                    _entries.Remove(id);
            }
        }

        public void Freeze()
        {
            lock (_gate) IsFrozen = true;
        }

        public void ResetSession()
        {
            lock (_gate)
            {
                IsFrozen = false;
                foreach (var e in _entries.Values) e.DisabledReason = null;
            }
        }

        public void DisableForSession(string id, string reason)
        {
            lock (_gate)
            {
                if (_entries.TryGetValue(id, out var e) && e.DisabledReason == null)
                {
                    e.DisabledReason = reason;
                    ModLog.Error($"{_kind} '{id}' ({e.Source}) disabled until the end of the session: {reason}");
                }
            }
        }

        public Entry GetEntry(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (_gate) return _entries.TryGetValue(id, out var e) ? e : null;
        }

        public List<Entry> Snapshot()
        {
            lock (_gate) return _entries.Values.OrderBy(e => e.IsThirdParty).ThenBy(e => e.Id, StringComparer.Ordinal).ToList();
        }

        private void RaiseChanged()
        {
            try { Changed?.Invoke(); }
            catch (Exception ex) { ModLog.Error($"{_kind}: Changed handler failed.", ex); }
        }
    }
}
