using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DornBattlePass
{
    // Exclusive reservation persists before an external mail operation. A reservation
    // without a completion marker remains blocked until an administrator investigates.
    public sealed class MailClaimJournal
    {
        private readonly string root;
        private readonly Func<string, string, string> translate;
        public MailClaimJournal(string root) : this(root, (english, portuguese) => english) { }
        public MailClaimJournal(string root, Func<string, string, string> translate)
        {
            this.root = root ?? throw new ArgumentNullException(nameof(root));
            this.translate = translate ?? ((english, portuguese) => english);
        }

        private string DirectoryFor(string steamId)
        {
            ulong value;
            if (steamId == null || steamId.Length != 17 || !ulong.TryParse(steamId, out value) || value < 76561197960265728UL)
                throw new ArgumentException(translate("Invalid SteamID64", "SteamID64 inválido"), nameof(steamId));
            return Path.Combine(root, steamId);
        }

        private string PathFor(string steamId, string identity)
        {
            if (string.IsNullOrWhiteSpace(identity) || identity.Length > 2048) throw new ArgumentException(translate("Invalid identity", "Identidade inválida"), nameof(identity));
            using (var hash = SHA256.Create())
            {
                var bytes = hash.ComputeHash(Encoding.UTF8.GetBytes(identity));
                var name = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
                return Path.Combine(DirectoryFor(steamId), name + ".pending");
            }
        }

        public bool TryReserve(string steamId, string identity, string details)
        {
            var path = PathFor(steamId, identity);
            Directory.CreateDirectory(DirectoryFor(steamId));
            try
            {
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                using (var writer = new StreamWriter(file, new UTF8Encoding(false)))
                {
                    writer.Write(details ?? "");
                    writer.Flush();
                    file.Flush(true);
                }
                return true;
            }
            catch (IOException) { if (File.Exists(path)) return false; throw; }
        }

        public bool IsReserved(string steamId, string identity) { return File.Exists(PathFor(steamId, identity)); }
        public bool IsCompleted(string steamId, string identity) { return File.Exists(PathFor(steamId, identity) + ".done"); }

        public void MarkCompleted(string steamId, string identity)
        {
            var pending = PathFor(steamId, identity);
            File.Move(pending, pending + ".done");
        }

        public bool IsBlocked(string steamId, string identity)
        {
            var pending = PathFor(steamId, identity);
            return File.Exists(pending) || File.Exists(pending + ".done");
        }

        public bool ArchiveForReset(string steamId, string identity)
        {
            var pending = PathFor(steamId, identity);
            var completed = pending + ".done";
            var suffix = ".reset." + Guid.NewGuid().ToString("N");
            var archived = false;
            if (File.Exists(completed)) { File.Move(completed, completed + suffix); archived = true; }
            if (File.Exists(pending)) { File.Move(pending, pending + suffix); archived = true; }
            return archived;
        }

        public bool ReleasePending(string steamId, string identity)
        {
            var pending = PathFor(steamId, identity);
            if (!File.Exists(pending) || File.Exists(pending + ".done")) return false;
            File.Move(pending, pending + ".released." + Guid.NewGuid().ToString("N"));
            return true;
        }
    }
}
