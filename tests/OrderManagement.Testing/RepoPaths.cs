namespace OrderManagement.Testing;

public static class RepoPaths
{
    private static readonly Lazy<string> s_root = new(FindRoot);

    public static string Root => s_root.Value;

    public static string Resolve(string repoRelativePath) => Path.Combine(Root, repoRelativePath);

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "OrderManagement.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root (OrderManagement.slnx) not found above " + AppContext.BaseDirectory);
    }
}
