# 03: Sender request shape and send mode

**What to build:** Both send endpoints accept `count`, `payloadSizeBytes`
and send mode, so one request can send many messages of a chosen size through
either of the library's send code paths.

**Blocked by:** 02 (Topic path: topic send to Topic Consumer API)

**Status:** done

- [x] Request body has `count` (1 to 100, default 1), `payloadSizeBytes`
      (0 to 200,000, default 1024) and `mode` (`single` or `batch`, default
      `single`).
- [x] `single` calls the library sender once per message; `batch` calls the
      collection overload once.
- [x] Messages are built by a message factory with a fresh `Id`, `SentAt`
      set at creation and generated padding of the requested size.
- [x] Response is `202 Accepted` with the library's send status and message
      IDs; invalid input returns `400` problem details; a failed send
      returns `500` problem details.
- [x] Endpoints have OpenAPI metadata.
- [x] Integration tests cover both send modes on both endpoints (consumers
      receive exactly `count` messages) and each validation rule.

## Comments

Implementation notes and decisions made during the unattended run:

- Shared sending code lives in `SenderApi/Common/Sending`: the request and
  response types, `MessageFactory`, `MessageDispatcher` (send mode),
  `SendMessagesHandler` (create, send, map to HTTP result) and the
  `AddMessageSending`/`UseMessageSending` startup extensions. Each endpoint
  feature folder keeps its own thin endpoint that passes its message type.
- Validation uses the .NET 10 built-in minimal API validation
  (`AddValidation`) with `[Range]` and `[AllowedValues]` on the request.
  `mode` is a string (`single` or `batch`, case-sensitive) rather than an
  enum, so an unknown value produces a `400` validation problem instead of a
  JSON binding failure.
- An empty request body is accepted and uses the defaults, so the
  walking-skeleton tests that post no body still pass.
- `status` in the `202` response is serialized as the `SendStatus` name
  (`Sent`, `Skipped`).
- A failed send returns `500` problem details in both library modes: an
  exception from the library (the default, not best-effort) goes through
  `UseExceptionHandler`, and a `SendStatus.Failed` result (best-effort) is
  mapped explicitly and includes the IDs of messages that were sent.
- In `single` mode, sending stops at the first `Failed` result. The overall
  status is `Sent` if any message was sent and `Skipped` if all were skipped.
- Padding is `payloadSizeBytes` ASCII characters, so its UTF-8 size equals
  the requested byte count. One padding string is shared by the messages of
  a request.
- "`batch` calls the collection overload once" is verified by code reading,
  not a test, because the spec forbids mocking the library.
- Tests: both send modes on both endpoints (exact `count` received, with a
  2-second grace period to catch extra deliveries, and `count` distinct
  message IDs), every validation bound on both endpoints, failed sends in
  both library modes on both endpoints, and the OpenAPI document. The test
  seam is the one fixed by the spec's Testing Decisions; no human was
  available to confirm it.
- Checks run: solution build (warnings as errors), full integration suite
  (22 passed), `dotnet format whitespace --verify-no-changes`, and a
  two-axis code review whose actionable findings were applied.
- markdownlint was not run on this ticket file because it is not installed
  locally.
