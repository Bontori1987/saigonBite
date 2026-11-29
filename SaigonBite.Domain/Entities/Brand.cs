// ---------------------------------------------------------------------------
// Version  : 1.1  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : Merged DeletedAt and DeletedBy from the M3 MenuEntities.cs version. Kept LogoUrl, which that version dropped (FR13).
// Previous : 1.0 (28 Nov 2026, M1)
// ---------------------------------------------------------------------------
using System;
using System.Collections.Generic;

namespace SaigonBite.Domain.Entities;

/// <summary>
/// A virtual food brand cooked by one or more hubs (A-11: many-to-many).
/// Minimal shape for UC1 browsing. UC3 (M3) owns the management side.
///
/// Soft-delete per FR13: a brand is referenced by past order lines and by report R1, so it is
/// flagged rather than removed. DeletedAt and DeletedBy come from M3's version and feed NFR7.
/// </summary>
public sealed class Brand
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>FR13: a brand carries a logo.</summary>
    public string? LogoUrl { get; set; }

    // ---- Soft-delete, FR13 + NFR7 -------------------------------------------------------

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }

    public List<Hub> Hubs { get; set; } = new();
    public List<MenuItem> MenuItems { get; set; } = new();
}
