using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// The club office side panel menu: the items placed in the Club office menu on the Website menus screen, hidden ones left out.
/// Every item goes to a page of the app (#/...); the browser leaves out pages the signed-in role cannot open, using the
/// same roles as the pages themselves (each page's API checks them again).
/// </summary>
[ApiController, Route("api/office-menu"), Authorize(Roles = "Admin,Secretary,Treasurer")]
public class OfficeMenuController(ClubDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<List<SiteMenuNode>> Get() =>
        SiteContentRules.BuildTree(await db.SiteMenuItems.AsNoTracking().ToListAsync(), MenuPlacement.Office, membersView: true);
}
