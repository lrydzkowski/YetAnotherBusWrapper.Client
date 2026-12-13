# 04: Sender API key protection

**What to build:** Send endpoints reject callers without the right API key.

**Blocked by:** 01 (Walking skeleton: queue send to Queue Consumer API)

**Status:** done

- [x] An endpoint filter in the shared hosting module checks the `X-Api-Key`
      header against the key from configuration using a constant-time
      comparison.
- [x] Missing or wrong keys return `401`; the filter is applied to every send
      endpoint.
- [x] Startup fails with a descriptive error when no API key is configured.
- [x] Integration tests cover missing, wrong and correct keys.

## Comments

Implementation notes and decisions made during the unattended run:

- The shared hosting module has `Security/ApiKeyOptions`,
  `ApiKeyEndpointFilter` and `ApiKeyHostingExtensions`. `AddApiKeyProtection`
  registers the options and `RequireApiKey()` adds the filter and `401`
  OpenAPI response metadata to an endpoint. Both send endpoints call
  `RequireApiKey()` in their mapping chain.
- The key is the top-level configuration value `ApiKey`. The deployment
  ticket (08) must use the `ApiKey` app setting name for the Key Vault
  reference. `appsettings.json` ships `"ApiKey": ""`, so a missing secret
  fails startup.
- The filter hashes both keys with SHA-256 and compares the hashes with
  `CryptographicOperations.FixedTimeEquals`, so the comparison time does not
  depend on the key length or content. A request with the header sent more
  than once is rejected.
- A missing key fails startup through options validation with
  `ValidateOnStart`, with the message "Configuration value 'ApiKey' is
  required to protect endpoints with the 'X-Api-Key' header." Validation runs
  at host start rather than in `AddApiKeyProtection`, so the check also sees
  configuration that `WebApplicationFactory` adds during `Build()`.
- A wrong or missing key returns an empty `401` (`TypedResults.Unauthorized`).
- Known ordering limitation: minimal API body binding and the .NET 10
  built-in validation filter run before user endpoint filters. An
  unauthenticated request with a malformed or invalid body therefore gets
  `400`, not `401`. It still cannot send messages. I kept the endpoint filter
  because the ticket requires one. Middleware or an authentication handler
  would put the key check first, if that ordering matters later.
- The test factory sets `ApiKey` and adds the `X-Api-Key` header to every
  client it creates, so existing send tests stay authenticated.
  `SenderApiKeyTests` replaces the header per case. The tests cover a missing
  key, an empty key, a wrong key, a near miss (suffix, different case) and the
  correct key on both endpoints, plus startup failure for a null, empty and
  whitespace key. The OpenAPI test now expects `401` among the responses.
- Checks run: solution build (warnings as errors), full integration suite
  (37 passed), `dotnet format whitespace --verify-no-changes`, and a two-axis
  code review. Applied findings: tests reuse `ApiKeyEndpointFilter.HeaderName`
  and `ApiKeyOptions.ConfigurationKey` instead of duplicated literals, and a
  helper removes duplicated client setup.
- markdownlint (default rules, no repository configuration) passes on this
  ticket file.
