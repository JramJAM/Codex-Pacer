using System;
using System.IO;

namespace Pacer
{
    internal sealed class ModeChoice
    {
        readonly string file;
        public bool Weekly { get; private set; }
        public string Warning { get; private set; }

        public ModeChoice(string directory)
        {
            file = Path.Combine(directory, "mode.txt");
            try { Weekly = Read(); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (FormatException)
            {
                Warning = "Invalid saved mode. Using Daily Allowance. Switch modes to repair it.";
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                Warning = "Cannot read the saved mode. Check folder permissions and try again.";
            }
        }

        bool Read()
        {
            if (new FileInfo(file).Length > 64) throw new FormatException();
            switch (File.ReadAllText(file).Trim())
            {
                case "daily": return false;
                case "weekly": return true;
                default: throw new FormatException();
            }
        }

        public void Set(bool weekly)
        {
            Weekly = weekly;
            try
            {
                Save();
                Warning = null;
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                Warning = "Mode changed for this session only. Check folder permissions and retry.";
            }
        }

        void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, Weekly ? "weekly" : "daily");
                if (File.Exists(file))
                {
                    string backup = null;
                    try { Read(); }
                    catch (FormatException) { backup = temporary + ".damaged"; }
                    File.Replace(temporary, file, backup);
                }
                else File.Move(temporary, file);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
