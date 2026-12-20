using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Straapp.Application.Versioning;

namespace Straapp.Api.Controllers;

/// <summary>Which build is running, so a deploy can be checked. Needs no login and shows no secrets.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/version")]
public sealed class VersionController : ControllerBase
{
    private static readonly AppVersionInfo Current = AppVersionInfo.FromAssembly(typeof(VersionController).Assembly);

    /// <summary>The app's version (from the VERSION file), the commit and the build time.</summary>
    [HttpGet]
    public AppVersionInfo Get() => Current;
}
