# Known issues

Defects found but **not fixed in this branch**, each with the reason it was left alone and what it
would take to fix. One entry per defect. Add new ones at the top.

---

## POST-404 · A failed POST reports 400 instead of what actually happened

| | |
|---|---|
| **Found** | 01 Dec 2026, by M1 (Hứa Thục Nhi, 523C0021) |
| **Where** | `src/SaigonBite.Web/Program.cs` + `src/SaigonBite.Web/Controllers/HomeController.cs` |
| **Owner** | Shared skeleton — M2 (Đức, 523C0007) as tech lead |
| **Severity** | Low for the demo, but it misreports every failed POST in the application |
| **Status** | **Fixed** on `chore/fixes` (07 Dec 2026, M2) — see *Resolution* below. The sections after it are the original report, kept as history |

### Resolution

Applied on 07 Dec 2026 by M2 (Đức, 523C0007), owner of `HomeController.cs`, now that the shared
skeleton is no longer in the middle of a pull request. `[IgnoreAntiforgeryToken]` was added to
`HomeController.Status` and `HomeController.Error`, exactly as proposed below.

- `TC-DEV-06` and `TC-DEV-07` were pasted back into `DevSwitchTests.cs` and pass.
- One side effect was found that the first verification did not mention: the refusal page now renders,
  and its language form carries an anti-forgery token, so a refused request can set the anti-forgery
  cookie. `TC-DEV-01` used to assert that no `Set-Cookie` header exists at all and failed on that.
  It now asserts that the authentication cookie is never set, which is the claim it was written to make.

---

### What happens

Send a POST to any URL that has no endpoint:

```
POST /definitely-not-a-route   ->  400 Bad Request   (empty body)
```

The correct answer is 404, or 405 for a path that only serves GET. 400 is wrong and actively
misleading: the caller is told the request was malformed, when in fact the route does not exist.

### Why

`Program.cs` has:

```csharp
app.UseStatusCodePagesWithReExecute("/status/{0}");
```

Re-execution **keeps the original request method**. So a POST that produced a 404 is re-executed as
a POST to `/status/404`. That path is a real MVC action — `HomeController.Status` — and the global
filter added a few lines earlier applies to it:

```csharp
o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());   // NFR4(d)
```

The re-executed POST carries no anti-forgery token, so the filter rejects it with 400, and **that
400 replaces the status code the caller should have seen**. The response body is empty, which is why
the cause is not obvious from the outside: `AntiforgeryValidationFailedResult` is a bare
`BadRequestResult`.

### The fix

Two attributes:

```csharp
[Route("status/{code:int}"), AllowAnonymous, IgnoreAntiforgeryToken]
public IActionResult Status(int code) => View(code);

[Route("error"), AllowAnonymous, IgnoreAntiforgeryToken]
public IActionResult Error() => View("Status", 500);
```

This is safe. Both actions render a number and change nothing, and both are already `AllowAnonymous`,
so there is no CSRF surface to protect. NFR4(d) is untouched for every form that does change state.

Verified on 01 Dec 2026 with the fix applied:

```
POST /definitely-not-a-route   ->  405 Allow=GET,HEAD   (was 400)
POST /status/404               ->  200 OK               (was 400)
```

### Why it is not fixed

`HomeController.cs` is the shared skeleton and belongs to M2, not to UC1/UC4. The fix changes
behaviour for the whole application, including UC2's forms and UC3/UC5/UC6's future forms, so M1
decided on 01 Dec 2026 not to carry an out-of-scope change into the UC1 + UC4 pull request on the day
of the deadline. Reverted with `git checkout -- src/SaigonBite.Web/Controllers/HomeController.cs`.

### How it was found, and what it cost

It surfaced while writing `TC-DEV-01` in `tests/SaigonBite.Tests/DevSwitchTests.cs`, which asserts
that `/dev/switch` does not exist outside Development. The test expected 404 and got 400, and the 400
looked exactly like the guard having failed — so two wrong fixes were attempted on the guard before
the real cause was measured with a probe over eight routes. The lesson is in `TC-DEV-01`'s comment:
assert absence by comparing against a path that was never registered, not by hard-coding a status.

### What the lack of a fix costs

- `TC-DEV-01` cannot assert an exact status and compares against a control request instead. That is
  arguably the better test, so nothing is lost there.
- Two regression tests that did pin this behaviour, `TC-DEV-06` and `TC-DEV-07`, were removed along
  with the fix. They were never committed, so they exist nowhere but here. **If the fix is ever
  applied, paste these back into `DevSwitchTests.cs`** — both passed with the fix in place:

  ```csharp
  private static readonly HttpStatusCode[] NoEndpoint =
      [HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed];

  [Fact(DisplayName = "TC-DEV-06: a POST to a route that does not exist is refused by routing, not by anti-forgery (regression)")]
  public async Task A_post_to_a_missing_route_is_not_a_token_error()
  {
      foreach (var client in new[] { _app.Client(null), _app.Client("Admin") })
      {
          var response = await client.PostAsync("/definitely-not-a-route",
              new FormUrlEncodedContent(new Dictionary<string, string>()));

          Assert.NotEqual(HttpStatusCode.BadRequest, response.StatusCode);
          Assert.Contains(response.StatusCode, NoEndpoint);
      }
  }

  [Fact(DisplayName = "TC-DEV-07: the status page still renders when it arrives as a POST (regression)")]
  public async Task The_status_page_survives_a_post()
  {
      var response = await _app.Client(null).PostAsync("/status/404",
          new FormUrlEncodedContent(new Dictionary<string, string>()));

      // 200 because this is a direct request for the page itself, not an error being handled.
      Assert.Equal(HttpStatusCode.OK, response.StatusCode);
  }
  ```
- Anyone debugging a failing form in any use case will see 400 and look for a model-binding or token
  problem that is not there.
