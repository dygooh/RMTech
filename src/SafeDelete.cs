using System.IO;

namespace ResetExplode;

/// <summary>Exclusão que não para no primeiro arquivo em uso e nunca segue atalhos de pasta (junções e links).</summary>
public static class SafeDelete
{
    /// <summary>Apaga o conteúdo da pasta e mantém a pasta. Devolve quantos itens ficaram por estarem em uso ou sem permissão.</summary>
    public static int Contents(string folder, IReadOnlyCollection<string>? keep = null)
    {
        var root = new DirectoryInfo(folder);
        // Se a própria pasta for um link, o conteúdo está em outro lugar: não é o que se pediu para limpar.
        if (!root.Exists || IsLink(root)) return 0;

        FileSystemInfo[] items;
        try { items = root.GetFileSystemInfos(); }
        catch { return 1; }

        int left = 0;
        foreach (var item in items)
        {
            if (keep != null && keep.Contains(item.FullName, StringComparer.OrdinalIgnoreCase)) continue;
            try
            {
                if (item is DirectoryInfo dir && !IsLink(dir))
                {
                    int inside = Contents(dir.FullName, keep);
                    left += inside;
                    bool holdsKept = keep != null && keep.Any(k => k.StartsWith(dir.FullName + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
                    if (inside > 0 || (holdsKept && dir.EnumerateFileSystemInfos().Any())) continue;
                }
                if (item.Attributes.HasFlag(FileAttributes.ReadOnly)) item.Attributes &= ~FileAttributes.ReadOnly;
                item.Delete(); // em um link, remove só o link
            }
            catch { left++; }
        }
        return left;
    }

    /// <summary>Apaga a pasta inteira. Devolve true se ela não existe mais.</summary>
    public static bool Folder(string folder)
    {
        var dir = new DirectoryInfo(folder);
        if (!dir.Exists) return true;
        try
        {
            if (!IsLink(dir) && Contents(folder) > 0) return false;
            dir.Delete();
            return true;
        }
        catch { return false; }
    }

    private static bool IsLink(FileSystemInfo item) => item.Attributes.HasFlag(FileAttributes.ReparsePoint);
}
