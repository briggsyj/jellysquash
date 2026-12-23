using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mime;
using Jellyfin.Plugin.Jellysquash.Profiles;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Jellysquash.Api;

/// <summary>
/// Lists profile pictures that are large or in a poor format. Administrators only.
/// </summary>
[ApiController]
[Route("Jellysquash")]
[Authorize(Policy = Policies.RequiresElevation)]
public class ProfilePicturesController : ControllerBase
{
    private readonly IUserManager _users;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfilePicturesController"/> class.
    /// </summary>
    /// <param name="users">Jellyfin's users.</param>
    public ProfilePicturesController(IUserManager users)
    {
        _users = users;
    }

    /// <summary>Gets the pictures to warn about, largest first.</summary>
    /// <returns>The warnings.</returns>
    [HttpGet("ProfilePictures")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [Produces(MediaTypeNames.Application.Json)]
    public ActionResult<IReadOnlyList<ProfilePictureWarning>> Get()
        => _users.GetUsers()
            .Select(u => ProfilePictureCheck.Check(u.Id, u.Username, u.ProfileImage?.Path))
            .OfType<ProfilePictureWarning>()
            .OrderByDescending(w => w.Bytes)
            .ToList();
}
