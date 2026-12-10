using System.Runtime.InteropServices;

namespace OrderManagement.SharedKernel;

/// <summary>Normalized offset pagination input: page starts at 1, page size is clamped to <see cref="MaxPageSize"/>.</summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct PageRequest
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public PageRequest(int? page = null, int? pageSize = null)
    {
        Page = Math.Max(page ?? 1, 1);
        PageSize = Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize);
    }

    public int Page { get; }

    public int PageSize { get; }

    public int Skip => (Page - 1) * PageSize;
}
