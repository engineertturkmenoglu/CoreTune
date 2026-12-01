using System;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32;

namespace CoreTune
{
    /// <summary>
    /// CoreTune yönetici olarak çalıştığı için okuduğu / yüklediği dosyaların yalnızca yöneticilerce
    /// değiştirilebilir olması gerekir. %ProgramData% altındaki klasörlere varsayılan olarak standart
    /// kullanıcılar da dosya ekleyebildiğinden veri klasörü burada kilitlenir ve dosyalar doğrulanır.
    /// </summary>
    public static class SecureFs
    {
        static readonly SecurityIdentifier Sys = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        static readonly SecurityIdentifier Adm = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        static readonly SecurityIdentifier Users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        static readonly SecurityIdentifier TI = new SecurityIdentifier("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");

        const FileSystemRights WriteRights =
            FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.WriteExtendedAttributes |
            FileSystemRights.WriteAttributes | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.Delete |
            FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

        static bool IsAdminSid(IdentityReference r)
        {
            var s = r as SecurityIdentifier;
            return s != null && (s == Sys || s == Adm || s == TI);
        }

        /// <summary>UAC kapalıysa yönetici kullanıcının oluşturduğu dosyaların sahibi kullanıcının kendisidir.</summary>
        static bool IsTrustedOwner(IdentityReference owner)
        {
            if (IsAdminSid(owner)) return true;
            try
            {
                object lua = TweakEngine.Read(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA");
                bool uacOff = lua is int && (int)lua == 0;
                var me = WindowsIdentity.GetCurrent().User;
                return uacOff && me != null && owner is SecurityIdentifier && (SecurityIdentifier)owner == me;
            }
            catch { return false; }
        }

        /// <summary>Yönetici olmayan bir hesabın bu nesneyi değiştirebilmesine izin veren kural var mı?</summary>
        static bool NonAdminCanWrite(FileSystemSecurity sec)
        {
            foreach (FileSystemAccessRule r in sec.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (r.AccessControlType != AccessControlType.Allow) continue;
                if ((r.PropagationFlags & PropagationFlags.InheritOnly) != 0) continue;
                if ((r.FileSystemRights & WriteRights) == 0) continue;
                if (!IsAdminSid(r.IdentityReference)) return true;
            }
            return false;
        }

        /// <summary>
        /// Dosya ve bulunduğu klasör yalnızca SYSTEM / Yöneticiler / TrustedInstaller tarafından
        /// değiştirilebiliyorsa true döner (yönetici olarak yüklenecek / çalıştırılacak dosyalar için).
        /// </summary>
        public static bool IsAdminOnly(string file)
        {
            try
            {
                var fs = File.GetAccessControl(file);
                if (!IsTrustedOwner(fs.GetOwner(typeof(SecurityIdentifier))) || NonAdminCanWrite(fs)) return false;
                var ds = Directory.GetAccessControl(Path.GetDirectoryName(file));
                if (!IsTrustedOwner(ds.GetOwner(typeof(SecurityIdentifier))) || NonAdminCanWrite(ds)) return false;
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// Exe'nin yönetici olarak (UAC sormadan) otomatik çalıştırılması güvenli mi? Exe, klasörü ve üst
        /// klasörlerinin hiçbiri yönetici olmayan bir hesap tarafından değiştirilemiyor / taşınamıyor olmalı
        /// (ör. Program Files uygun, Masaüstü / İndirilenler uygun değil).
        /// </summary>
        public static bool IsSafeToRunElevated(string exe)
        {
            try
            {
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe) || !IsAdminOnly(exe)) return false;
                var d = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(exe)));
                while (d != null)
                {
                    var ds = d.GetAccessControl();
                    // Bu klasör silinip / taşınıp yerine başkası konabilir mi?
                    if (NonAdminHas(ds, FileSystemRights.Delete | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership)) return false;
                    var parent = d.Parent;
                    if (parent != null && NonAdminHas(parent.GetAccessControl(),
                            FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership)) return false;
                    if (!IsTrustedOwner(ds.GetOwner(typeof(SecurityIdentifier)))) return false;
                    d = parent;
                }
                return true;
            }
            catch { return false; }
        }

        static bool NonAdminHas(FileSystemSecurity sec, FileSystemRights rights)
        {
            foreach (FileSystemAccessRule r in sec.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (r.AccessControlType != AccessControlType.Allow) continue;
                if ((r.PropagationFlags & PropagationFlags.InheritOnly) != 0) continue;
                if ((r.FileSystemRights & rights) == 0) continue;
                if (!IsAdminSid(r.IdentityReference)) return true;
            }
            return false;
        }

        /// <summary>
        /// Veri klasörünü yalnızca yöneticilerin yazabileceği hâle getirir. Yönetici olmayan bir hesabın
        /// oluşturduğu (sahibi güvenilir olmayan) dosya / klasörler ".untrusted" olarak yeniden adlandırılır
        /// ve hiçbir zaman okunmaz.
        /// </summary>
        public static void HardenDataDir(string dir)
        {
            try
            {
                if (Directory.Exists(dir))
                {
                    bool ok = false;
                    try { ok = IsTrustedOwner(Directory.GetAccessControl(dir).GetOwner(typeof(SecurityIdentifier))); } catch { }
                    if (!ok) Quarantine(dir, true);
                }
                Directory.CreateDirectory(dir);

                var sec = new DirectorySecurity();
                sec.SetOwner(Adm);
                sec.SetAccessRuleProtection(true, false);
                var inh = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
                sec.AddAccessRule(new FileSystemAccessRule(Sys, FileSystemRights.FullControl, inh, PropagationFlags.None, AccessControlType.Allow));
                sec.AddAccessRule(new FileSystemAccessRule(Adm, FileSystemRights.FullControl, inh, PropagationFlags.None, AccessControlType.Allow));
                sec.AddAccessRule(new FileSystemAccessRule(Users, FileSystemRights.ReadAndExecute, inh, PropagationFlags.None, AccessControlType.Allow));
                Directory.SetAccessControl(dir, sec);

                ResetChildren(dir);
            }
            catch { }
        }

        static void ResetChildren(string dir)
        {
            foreach (var sub in Directory.GetDirectories(dir))
            {
                if (sub.EndsWith(".untrusted", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var ds = Directory.GetAccessControl(sub);
                    if (!IsTrustedOwner(ds.GetOwner(typeof(SecurityIdentifier)))) { Quarantine(sub, true); continue; }
                    var clean = new DirectorySecurity();
                    clean.SetOwner(Adm);
                    clean.SetAccessRuleProtection(false, false);
                    Directory.SetAccessControl(sub, clean);
                    ResetChildren(sub);
                }
                catch { Quarantine(sub, true); }
            }
            foreach (var f in Directory.GetFiles(dir))
            {
                if (f.EndsWith(".untrusted", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var fs = File.GetAccessControl(f);
                    if (!IsTrustedOwner(fs.GetOwner(typeof(SecurityIdentifier)))) { Quarantine(f, false); continue; }
                    var clean = new FileSecurity();
                    clean.SetOwner(Adm);
                    clean.SetAccessRuleProtection(false, false);
                    File.SetAccessControl(f, clean);
                }
                catch { Quarantine(f, false); }
            }
        }

        static void Quarantine(string path, bool isDir)
        {
            string target = path + "." + DateTime.Now.Ticks + ".untrusted";
            try
            {
                if (isDir) Directory.Move(path, target); else File.Move(path, target);
                return;
            }
            catch { }
            try { if (isDir) Directory.Delete(path, true); else File.Delete(path); } catch { }
        }
    }
}
