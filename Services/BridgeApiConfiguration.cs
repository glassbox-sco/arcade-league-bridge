namespace ArcadeLeagueBridge;

internal static class BridgeApiConfiguration
{
    // This is the same public Supabase project URL and publishable key used by
    // the Arcade League website. Publishable keys are not secrets. Never put a
    // Supabase service-role/secret key in this Windows application.
    internal const string SupabaseUrl = "https://ngdfshtwxsadeuieftcz.supabase.co";
    internal const string PublishableKey = "sb_publishable_mnjIrJzoCu8Cez1q-AGq6w_JD3bMfRe";
    internal const string FunctionName = "arcade-bridge-api";
    internal static string FunctionUrl => $"{SupabaseUrl.TrimEnd('/')}/functions/v1/{FunctionName}";
}
