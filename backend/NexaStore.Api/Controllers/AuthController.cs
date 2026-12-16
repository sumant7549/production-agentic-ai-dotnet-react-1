using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NexaStore.Api.Security;
using NexaStore.Infrastructure.AI;

namespace NexaStore.Api.Controllers
{
    [ApiController]
    [Route("api/auth")]
    [Tags("Local development authentication")]
    public sealed class AuthController(
    IWebHostEnvironment environment,
    SecurityOptions options,
    DevelopmentTokenService tokens,
    CommerceAgentOptions commerce) : ControllerBase
    {
        [AllowAnonymous]
        [HttpPost("development-token/{role}")]
        public ActionResult<object> CreateDevelopmentToken(string role)
        {
            if (!environment.IsDevelopment() || !options.EnableDevelopmentTokens) return NotFound();
            var normalized = role.Trim().ToLowerInvariant();
            var identity = normalized switch
            {
                NexaStoreRoles.Customer => ("demo-customer", NexaStoreRoles.Customer),
                NexaStoreRoles.OrderApprover => ("demo-order-approver", NexaStoreRoles.OrderApprover),
                NexaStoreRoles.SecurityAdmin => ("demo-security-admin", NexaStoreRoles.SecurityAdmin),
                _ => default
            };
            if (identity == default) return BadRequest(new { title = "Unsupported development role." });
            return Ok(new { accessToken = tokens.Create(identity.Item1, identity.Item2, commerce.CustomerId), tokenType = "Bearer", role = identity.Item2 });
        }
    }
}
