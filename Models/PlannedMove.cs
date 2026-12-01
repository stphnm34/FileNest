using System.IO;
namespace FileNest.Models;

public sealed record PlannedMove(string Source, string Destination)
{
    public string FileName => Path.GetFileName(Source);
    public string TargetFolder => Path.GetDirectoryName(Destination) ?? "";
}
