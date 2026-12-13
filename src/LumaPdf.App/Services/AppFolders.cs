using System.IO;
namespace LumaPdf.Services;
public static class AppFolders
{
    public static readonly bool Portable=File.Exists(Path.Combine(AppContext.BaseDirectory,"portable.flag"));
    public static string Mode=>Portable?"Portable":"Desktop";
    public static string Root=>Portable?Path.Combine(AppContext.BaseDirectory,"Data"):
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LumaPdf");
    public static string Instance=>Portable?Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes(AppContext.BaseDirectory.ToUpperInvariant())))[..16]:"Desktop";
}
