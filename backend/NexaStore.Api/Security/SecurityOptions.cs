namespace NexaStore.Api.Security
{
    public sealed class SecurityOptions
    {
        public const string SectionName = "Security";
        public string Issuer { get; init; } = "NexaStore";
        public string Audience { get; init; } = "NexaStore.Api";
        public string SigningKey { get; init; } = string.Empty;
        public int TokenLifetimeMinutes { get; init; } = 60;
        public bool EnableDevelopmentTokens { get; init; }

        public void Validate()
        {
            if (SigningKey.Length < 32)
                throw new InvalidOperationException("Security:SigningKey must contain at least 32 characters. Configure it through user-secrets or an environment variable.");
            if (TokenLifetimeMinutes is < 5 or > 480)
                throw new InvalidOperationException("Security:TokenLifetimeMinutes must be between 5 and 480.");
        }
    }

    public static class NexaStoreRoles
    {
        public const string Customer = "customer";
        public const string OrderApprover = "order-approver";
        public const string SecurityAdmin = "security-admin";
    }
    public static class NexaStorePolicies
    {
        public const string Customer = "Nexastore.Customer";
        public const string OrderApprover = "Nexastore.OrderApprover";
        public const string SecurityAdmin = "Nexastore.SecurityAdmin";
    }
}
