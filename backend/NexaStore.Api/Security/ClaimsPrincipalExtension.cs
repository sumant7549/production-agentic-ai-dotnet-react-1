using System.Security.Claims;

namespace NexaStore.Api.Security
{
    public static class ClaimsPrincipalExtension
    {
        public static Guid GetCustomerId(this ClaimsPrincipal principal)
        {
            var value = principal.FindFirstValue("customer_id");
            return Guid.TryParse(value, out var id)
                ? id
                : throw new UnauthorizedAccessException("The authenticated identity has no valid customer_id claim.");
        }

        public static string GetActorId(this ClaimsPrincipal principal) =>
            principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal.FindFirstValue("sub")
            ?? throw new UnauthorizedAccessException("The authenticated identity has no subject claim.");
    }
}
 