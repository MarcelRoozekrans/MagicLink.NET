namespace MagicLink.Samples.DeviceFlow;

/// <summary>A sign-in that failed for a reason the person can act on; its message says what happened.</summary>
internal sealed class DeviceFlowException(string message) : Exception(message);
