using Microsoft.AspNetCore.Mvc;

namespace BeachBuddy.V2;

[ApiController]
[V2Response]
[Route(ApiV2.Prefix)]
public abstract class ApiV2Controller : ControllerBase
{
}
