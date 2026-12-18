using DynamicDave.Umbraco.ListNavigator.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Api.Common.Attributes;
using Umbraco.Cms.Web.Common.Routing;

namespace DynamicDave.Umbraco.ListNavigator.Controllers;

[ApiController]
[BackOfficeRoute("dynamicdave-listnavigator/api/v{version:apiVersion}")]
[MapToApi(Constants.ApiName)]
public class DynamicDaveUmbracoListNavigatorApiControllerBase : ControllerBase
{
    protected StatusCodeResult Forbidden() => StatusCode(StatusCodes.Status403Forbidden);

    protected BadRequestObjectResult Error(string code) => BadRequest(new ErrorResponse { Error = code });

    protected NotFoundObjectResult NotFoundError(string code) => NotFound(new ErrorResponse { Error = code });

    protected ConflictObjectResult ConflictError(string code) => Conflict(new ErrorResponse { Error = code });
}
