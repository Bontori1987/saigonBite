// ---------------------------------------------------------------------------
// Version  : 1.0  (02 Dec 2026, M1 (Hua Thuc Nhi))
// Created  : One page of a list, plus the arithmetic every paged screen needs.
//            Shared by UC3 (menu items), UC5 (accounts) and UC6 (deliveries) so
//            the three Admin lists page the same way and the rules live once
//            (NFR2a).
// ---------------------------------------------------------------------------

namespace SaigonBite.Business.Common;

/// <summary>
/// Where the reader is in a list, and how long the list is.
///
/// Kept apart from <see cref="PagedList{T}"/> on purpose: the pager control needs these three
/// numbers and nothing else, and a shared Razor partial cannot take a generic model.
/// </summary>
public sealed record PageInfo(int Page, int PageSize, int TotalCount)
{
    /// <summary>The sizes the Admin may pick. Anything else is pulled to the nearest of these.</summary>
    public static readonly int[] AllowedSizes = [5, 10, 15, 20];

    public const int DefaultSize = 10;

    /// <summary>
    /// Keeps a hand-typed query string harmless: ?pageSize=100000 would otherwise undo the whole
    /// point of paging, and ?pageSize=0 would divide by zero below.
    /// </summary>
    public static int CleanSize(int? requested) =>
        requested is { } s && AllowedSizes.Contains(s) ? s : DefaultSize;

    /// <summary>A page number below 1 is treated as the first page rather than refused.</summary>
    public static int CleanPage(int? requested) => requested is { } p && p > 1 ? p : 1;

    /// <summary>At least 1, so an empty list still reads "page 1 of 1" instead of "1 of 0".</summary>
    public int TotalPages => TotalCount <= 0 ? 1 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public bool HasPrevious => Page > 1;
    public bool HasNext => Page < TotalPages;

    /// <summary>1-based index of the first row shown, for "11-20 of 57".</summary>
    public int FirstRow => TotalCount == 0 ? 0 : ((Page - 1) * PageSize) + 1;

    public int LastRow => Math.Min(Page * PageSize, TotalCount);
}

/// <summary>One page of rows together with the position of that page in the whole list.</summary>
public sealed record PagedList<T>(IReadOnlyList<T> Items, PageInfo Info)
{
    public static PagedList<T> Empty(int pageSize) =>
        new(Array.Empty<T>(), new PageInfo(1, pageSize, 0));
}
