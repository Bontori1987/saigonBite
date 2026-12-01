# UC4 Voucher — Vietnamese strings not yet in SharedResource.vi.resx

Owner: M1 (Hứa Thục Nhi, 523C0021) · 30 Nov 2026

> **Status: applied on 30 Nov 2026.** `SharedResource.vi.resx` went from 172 to 280 entries; no
> existing entry was changed or removed. The tables below are kept as the record of what was added
> and why, and as the review surface for the wording. The UC1 backlog named at the end is still open.

`SharedResource.vi.resx` currently holds **172** entries. UC4 introduced **108** new keys that are
not among them, so every one of them falls back to English when the visitor switches to VI. This
file is the backlog, with a proposed translation for each key, so applying it is a copy into the
resx rather than a translation pass.

## How to apply

Each key below is the English text exactly as it appears inside `L["..."]`. That text **is** the
resx `name`. Add one entry per row:

```xml
<data name="Search by code…" xml:space="preserve">
  <value>Tìm theo mã…</value>
</data>
```

Three rules worth stating, because getting any of them wrong is silent:

1. **The key must match the source character for character**, including the ellipsis `…` (not three
   dots), the en dash `–` and the minus sign `−`. These are not ASCII and a text editor that
   "helpfully" normalises them breaks the lookup with no error.
2. **Placeholders keep their numbers**, so `{0}` and `{1}` stay as they are and may be reordered in
   the Vietnamese sentence if that reads better.
3. **Money is already formatted** by `OrderDisplay.Vnd` before it reaches a placeholder, so a
   translation must never add "VND" or "₫" next to a `{0}` that already carries it.
4. **Lookup is case-sensitive, and three pairs in this backlog differ only by case.** `Orders` and
   `orders`, `to` and `To`, `Fixed amount` and `fixed amount` are six distinct keys, not three.
   `orders`, `To` and no third already exist in the resx from UC2; the capitalised or lower-case
   partner listed below is a different key and still has to be added.

   This is worth stating because it is easy to check wrongly, not only to type wrongly: a
   PowerShell hashtable (`@{}`) compares keys **case-insensitively**, so a script that verifies the
   backlog with one will report `Orders` as already translated because `orders` exists, and the
   column header will quietly stay in English. Use
   `[System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)` or a
   `Dictionary[string,string]`, both of which compare ordinally.

## 1 · Admin list — `Views/Vouchers/Index.cshtml`

| English key | Vietnamese |
|---|---|
| A voucher is taken off the food total after the Quiet Kitchen discount, never off the delivery fee, and at most one applies to an order. | Voucher được trừ vào tiền món sau giảm giá Quiet Kitchen, không bao giờ trừ vào phí giao hàng, và mỗi đơn chỉ áp dụng được tối đa một voucher. |
| Search by code… | Tìm theo mã… |
| Live | Đang có |
| Deleted | Đã xoá |
| New voucher | Voucher mới |
| No voucher has been deleted. | Chưa có voucher nào bị xoá. |
| No voucher matches your search. | Không có voucher nào khớp với tìm kiếm. |
| Code | Mã |
| Discount | Giảm giá |
| Minimum order | Đơn tối thiểu |
| Valid | Hiệu lực |
| to | đến |
| State | Trạng thái |
| Orders | Số đơn |
| up to {0} | tối đa {0} |
| fixed amount | số tiền cố định |
| Delete | Xoá |
| Pausing a voucher and deleting it are different: a paused voucher still tells the customer it is switched off, a deleted one is simply not found. Either way, orders that already used it keep the discount they were charged. | Tạm dừng và xoá là hai việc khác nhau: voucher tạm dừng vẫn báo cho khách là đã bị tắt, còn voucher đã xoá thì đơn giản là không tìm thấy. Dù theo cách nào, những đơn đã dùng voucher vẫn giữ nguyên số tiền đã được giảm. |

## 2 · Create / edit form — `Views/Vouchers/Form.cshtml`

| English key | Vietnamese |
|---|---|
| Edit voucher | Sửa voucher |
| Create a voucher | Tạo voucher |
| The code is unique and compared without case. A percentage voucher needs a ceiling; a fixed voucher never takes the food total below zero. | Mã là duy nhất và không phân biệt hoa thường. Voucher theo phần trăm phải có mức trần; voucher số tiền cố định không bao giờ làm tiền món âm. |
| Voucher code | Mã voucher |
| This is what the customer types at checkout. | Đây là mã khách nhập khi thanh toán. |
| Discount type | Loại giảm giá |
| Percentage of the food | Phần trăm tiền món |
| Fixed amount | Số tiền cố định |
| Percentage (1–100) | Phần trăm (1–100) |
| Discount amount (VND) | Số tiền giảm (VND) |
| Maximum discount (VND) | Giảm tối đa (VND) |
| A percentage without a ceiling could discount any amount, so this is required. | Phần trăm mà không có mức trần thì có thể giảm bao nhiêu cũng được, nên bắt buộc phải nhập. |
| Minimum order value (VND) | Giá trị đơn tối thiểu (VND) |
| Checked against the items subtotal, before any discount. 0 means no minimum. | Được đối chiếu với tổng tiền món, trước mọi khoản giảm. Nhập 0 nghĩa là không yêu cầu tối thiểu. |
| Valid from | Hiệu lực từ |
| Valid to | Hiệu lực đến |
| Both days are included: a voucher runs from 00:00 on the first day to 23:59 on the last. | Tính cả hai ngày: voucher có hiệu lực từ 00:00 ngày đầu đến 23:59 ngày cuối. |
| Switched on | Đang bật |
| Switching a voucher off is not the same as deleting it: the customer is told it is no longer active instead of being told the code does not exist. | Tắt voucher không giống xoá voucher: khách sẽ được báo là voucher không còn hoạt động, chứ không phải là mã không tồn tại. |
| Save voucher | Lưu voucher |
| How this voucher will be applied | Voucher này sẽ được áp dụng thế nào |
| Items subtotal | Tổng tiền món |
| S, before anything is taken off | S, trước khi trừ bất cứ khoản nào |
| Quiet Kitchen discount | Giảm giá Quiet Kitchen |
| Q, 10% if the kitchen is quiet | Q, 10% nếu bếp đang vắng |
| This voucher | Voucher này |
| taken on (S − Q), never on S | tính trên (S − Q), không bao giờ trên S |
| The minimum order value is checked against S, but the discount itself is worked out on (S − Q). A fixed voucher is cut down so the food total stops at zero and never goes negative. | Giá trị đơn tối thiểu được đối chiếu với S, nhưng số tiền giảm lại được tính trên (S − Q). Voucher số tiền cố định sẽ bị cắt bớt để tiền món dừng ở 0 chứ không bao giờ âm. |

## 3 · Detail screen — `Views/Vouchers/Details.cshtml`

| English key | Vietnamese |
|---|---|
| Voucher detail | Chi tiết voucher |
| {0}% off the food, up to {1}. | Giảm {0}% tiền món, tối đa {1}. |
| {0} off the food. | Giảm {0} tiền món. |
| Orders of {0} or more. | Áp dụng cho đơn từ {0}. |
| No minimum order. | Không yêu cầu đơn tối thiểu. |
| This voucher was deleted on {0}. Customers can no longer apply it, and the code is free to use again. | Voucher này đã bị xoá vào {0}. Khách không còn áp dụng được, và mã đã được giải phóng để dùng lại. |
| This voucher is switched off. A customer who types the code is told it is no longer active. | Voucher này đang bị tắt. Khách nhập mã sẽ được báo là voucher không còn hoạt động. |
| This voucher's window closed on {0}. | Thời hạn của voucher này đã kết thúc vào {0}. |
| This voucher does not start until {0}. | Voucher này chỉ bắt đầu từ {0}. |
| Terms | Điều khoản |
| Value | Giá trị |
| Maximum discount | Giảm tối đa |
| Minimum order value | Giá trị đơn tối thiểu |
| Yes | Có |
| No | Không |
| Use so far | Đã sử dụng |
| Orders that used it | Số đơn đã dùng |
| Discount given | Tổng đã giảm |
| These figures are read from each order's price snapshot, so they report what was actually charged. Editing the terms above changes nothing for orders already placed. | Các số này được đọc từ bản ghi giá của từng đơn, nên phản ánh đúng số tiền đã thu. Sửa điều khoản ở trên không làm thay đổi gì với những đơn đã đặt. |
| Back to vouchers | Về danh sách voucher |

## 4 · Delete confirmation — `Views/Vouchers/Delete.cshtml`

| English key | Vietnamese |
|---|---|
| Delete voucher | Xoá voucher |
| Delete {0}? | Xoá {0}? |
| Deleting is a soft delete: the row stays, so orders that used this voucher keep the discount they were charged. Customers who type the code are simply told no such voucher exists. | Đây là xoá mềm: dòng dữ liệu vẫn được giữ, nên những đơn đã dùng voucher này vẫn giữ nguyên số tiền đã giảm. Khách nhập mã chỉ đơn giản được báo là không có voucher nào như vậy. |
| This voucher is already deleted. | Voucher này đã bị xoá rồi. |
| {0} orders already used this voucher, together worth {1} in discounts. Those orders are not touched. | Đã có {0} đơn dùng voucher này, tổng cộng {1} tiền giảm. Những đơn đó không bị ảnh hưởng. |
| If you only want to stop the voucher for a while, edit it and switch it off instead. A switched-off voucher tells the customer it is no longer active, which is friendlier than pretending it never existed. | Nếu bạn chỉ muốn tạm ngưng voucher một thời gian, hãy sửa và tắt nó thay vì xoá. Voucher bị tắt sẽ báo cho khách là voucher không còn hoạt động — tử tế hơn là làm như nó chưa từng tồn tại. |
| Yes, delete | Xoá |

## 5 · State badge — `Views/Vouchers/_State.cshtml`

| English key | Vietnamese |
|---|---|
| Usable | Dùng được |
| Paused | Tạm dừng |
| Scheduled | Chờ hiệu lực |
| Expired | Hết hạn |

`Deleted` is shared with section 1 and is listed there.

## 6 · FR20 checkout — `Views/Orders/Checkout.cshtml`

These sit in a UC1 file but belong to UC4 FR20, so they are listed here rather than in the UC1
backlog.

| English key | Vietnamese |
|---|---|
| Voucher | Voucher |
| Apply | Áp dụng |
| Voucher discount | Giảm giá voucher |
| No voucher applied. | Chưa áp dụng voucher. |
| The order can still be placed without it. | Bạn vẫn có thể đặt đơn mà không cần voucher. |
| Voucher {0} took {1} off. | Voucher {0} đã giảm {1}. |
| This voucher gives no discount on this order: the items are below its minimum. | Voucher này không giảm được cho đơn hiện tại: tiền món chưa đạt mức tối thiểu của voucher. |

`Voucher code` is shared with section 2 and is listed there.

## 7 · Validation messages — `VoucherService.cs` and `VoucherValidator.cs`

These reach the view through `ServiceResult` and are localized by key in the same way.

| English key | Vietnamese |
|---|---|
| This voucher does not exist or has been deleted. | Voucher này không tồn tại hoặc đã bị xoá. |
| This voucher does not exist or has already been deleted. | Voucher này không tồn tại hoặc đã bị xoá trước đó. |
| Enter the voucher code. | Hãy nhập mã voucher. |
| A voucher code can have at most {0} characters. | Mã voucher chỉ được dài tối đa {0} ký tự. |
| A voucher code cannot contain spaces: the customer has to type it. | Mã voucher không được chứa khoảng trắng, vì khách phải tự nhập mã. |
| Enter the percentage as a number, for example 10. | Hãy nhập phần trăm bằng số, ví dụ 10. |
| Enter the discount amount as a number, for example 50000. | Hãy nhập số tiền giảm bằng số, ví dụ 50000. |
| Enter the maximum discount in VND, for example 30000. | Hãy nhập mức giảm tối đa theo VND, ví dụ 30000. |
| Enter the minimum order value in VND, or 0 for no minimum. | Hãy nhập giá trị đơn tối thiểu theo VND, hoặc 0 nếu không yêu cầu. |
| The minimum order value cannot be negative. | Giá trị đơn tối thiểu không được là số âm. |
| Choose the first day the voucher is valid. | Hãy chọn ngày đầu tiên voucher có hiệu lực. |
| Choose the last day the voucher is valid. | Hãy chọn ngày cuối cùng voucher có hiệu lực. |
| That voucher code is already in use. | Mã voucher này đã được dùng. |
| A percentage voucher must be between 1% and 100%. | Voucher theo phần trăm phải nằm trong khoảng 1% đến 100%. |
| A percentage voucher needs a maximum discount. | Voucher theo phần trăm phải có mức giảm tối đa. |
| A fixed voucher must be worth more than 0 VND. | Voucher số tiền cố định phải lớn hơn 0 VND. |
| The valid-to date cannot be before the valid-from date. | Ngày kết thúc không được trước ngày bắt đầu. |
| The voucher could not be saved. | Không lưu được voucher. |

## 8 · FR20 resolver messages — `OrderService.ResolveVoucherAsync`

The three answers BR9 gives a customer. They are deliberately different sentences: see
`Catalog.cs`, where `IsActive` and `IsDeleted` are kept as two columns precisely so that these
three cases can be told apart.

| English key | Vietnamese |
|---|---|
| No voucher with that code. | Không có voucher nào với mã này. |
| That voucher is no longer active. | Voucher này không còn hoạt động. |
| That voucher is outside its validity dates. | Voucher này đang ngoài thời hạn sử dụng. |

## 9 · Flash messages — `VouchersController.cs`

Written with `_l[...]` rather than `@L[...]`, which is why a scan that only looks at views misses
them.

| English key | Vietnamese |
|---|---|
| Voucher “{0}” was created. | Đã tạo voucher “{0}”. |
| The voucher was saved. Orders already placed keep the discount they were charged. | Đã lưu voucher. Những đơn đã đặt vẫn giữ nguyên số tiền đã được giảm. |
| The voucher was deleted. Customers can no longer apply it; orders that used it are unchanged. | Đã xoá voucher. Khách không còn áp dụng được; những đơn đã dùng voucher không bị ảnh hưởng. |

The first key uses curly quotes `“”`, not `""`. Same rule as the ellipsis: copy it, do not retype it.

## Still open beyond UC4

About 80 UC1 strings are missing from the same file. They are a separate backlog and are **not**
listed here; this file is UC4 only, so it can be applied and reviewed on its own.
