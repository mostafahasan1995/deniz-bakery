namespace Gym.Updates;

/// <summary>An update step that did not work; <see cref="Code"/> is what the apps translate.</summary>
public sealed class UpdateException(string code, string message, Exception? inner = null) : Exception(message, inner)
{
    public string Code { get; } = code;
}

/// <summary>Codes in the update status and results.</summary>
public static class UpdateErrors
{
    /// <summary>product.json has no public key: updates are off.</summary>
    public const string NoKey = "update_no_key";

    /// <summary>No address answered (no internet, blocked, wrong address).</summary>
    public const string NoConnection = "update_no_connection";

    public const string BadSignature = "update_bad_signature";
    public const string BadManifest = "update_bad_manifest";
    public const string OtherProduct = "update_other_product";

    /// <summary>The file is not the one in the signed manifest.</summary>
    public const string BadFile = "update_bad_file";

    /// <summary>Not newer than the installed version.</summary>
    public const string NotNewer = "update_not_newer";

    /// <summary>The setup of the installed version is not on this PC, so there is nothing to go back to.</summary>
    public const string NoPreviousSetup = "update_no_previous_setup";

    /// <summary>The update button was pressed outside its hours.</summary>
    public const string OutsideHours = "update_outside_hours";

    /// <summary>The first address has no switch.json, or it cannot be read.</summary>
    public const string BadSwitch = "update_bad_switch";

    /// <summary>The release is here, but the switch is off again.</summary>
    public const string NotApproved = "update_not_approved";

    public const string DiskFull = "update_disk_full";
    public const string UnsafeFolder = "update_unsafe_folder";
    public const string SetupFailed = "update_setup_failed";
    public const string ServerNotHealthy = "update_not_healthy";
    public const string Interrupted = "update_interrupted";
    public const string Failed = "update_failed";
}
