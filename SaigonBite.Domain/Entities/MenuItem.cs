// ---------------------------------------------------------------------------
// Version  : 1.1  (29 Nov 2026, M1 (Hua Thuc Nhi))
// Changed  : Merged DeletedAt, DeletedBy, CreatedAt and the culture-aware Name property from M3. Kept ImageUrl (FR14).
// Previous : 1.0 (28 Nov 2026, M1)
// ---------------------------------------------------------------------------
using System;
using System.Globalization;

namespace SaigonBite.Domain.Entities;

/// <summary>
/// One dish on a brand's menu. Minimal shape for UC1 browsing and ordering.
/// UC3 (M3) owns the management side.
///
/// Soft-delete per FR17: a deleted item disappears from menus and search but must still show
/// in past orders and count in report R1. DeletedAt, DeletedBy, CreatedAt and the culture-aware
/// <see cref="Name"/> come from M3's version.
/// </summary>
public sealed class MenuItem
{
    public int Id { get; set; }

    public int BrandId { get; set; }
    public Brand? Brand { get; set; }

    /// <summary>NFR3b: every customer-facing label exists in both languages.</summary>
    public string NameEn { get; set; } = string.Empty;
    public string NameVi { get; set; } = string.Empty;

    /// <summary>From an admin-maintained list, e.g. noodles, rice, drinks (FR14).</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>Whole VND greater than 0 (FR14). Validated on the UC3 create/edit path.</summary>
    public decimal Price { get; set; }

    public string? Description { get; set; }

    /// <summary>FR14: a menu item carries an image.</summary>
    public string? ImageUrl { get; set; }

    /// <summary>FR18: an unavailable item is shown greyed out with no Add button.</summary>
    public bool IsAvailable { get; set; } = true;

    // ---- Soft-delete, FR17 + NFR7 -------------------------------------------------------

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    /// <summary>
    /// The name to show, picked from the current UI culture (NFR3b). Not a database column â€”
    /// the DbContext ignores it. Falls back to English when no Vietnamese name is set.
    /// </summary>
    public string Name =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "vi" && !string.IsNullOrWhiteSpace(NameVi)
            ? NameVi
            : NameEn;
}
