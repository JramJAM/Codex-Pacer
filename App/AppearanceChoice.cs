using System;
using System.IO;

namespace Pacer
{
    internal sealed class AppearanceChoice
    {
        readonly string file;
        public bool? Dark { get; private set; }
        public string Warning { get; private set; }

        public AppearanceChoice(string directory)
        {
            file = Path.Combine(directory, "appearance.txt");
            try
            {
                Dark = Read();
            }
            catch (FormatException)
            {
                Warning = "Invalid appearance setting. Choose a mode to repair it.";
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                Warning = "Cannot read the saved appearance. Check folder permissions.";
            }
        }

        bool? Read()
        {
            try
            {
                if (new FileInfo(file).Length > 32) throw new FormatException();
                switch (File.ReadAllText(file).Trim())
                {
                    case "dark": return true;
                    case "light": return false;
                    case "system": return null;
                    default: throw new FormatException();
                }
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        public void Set(bool? dark)
        {
            Dark = dark;
            try
            {
                Save();
                Warning = null;
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                Warning = "Appearance changed for this session only. Check folder permissions.";
            }
        }

        void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, Dark == null ? "system" : Dark.Value ? "dark" : "light");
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
