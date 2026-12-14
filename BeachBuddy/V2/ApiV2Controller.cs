using Microsoft.AspNetCore.Mvc;

namespace BeachBuddy.V2;

[ApiController]
[Route(ApiV2.Prefix)]
public abstract class ApiV2Controller : ControllerBase
{
}
