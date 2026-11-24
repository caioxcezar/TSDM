using Tsdm.Core;

namespace Tsdm.Scripting;

/// <summary>Exception thrown when SMO scripting fails for an object (OE-006 §7.4, §11 #13).</summary>
public sealed class SmoScriptingException : Exception
{
    public SmoScriptingException(
        string objectType,
        string objectName,
        string reason,
        bool isEncrypted = false,
        Exception? innerException = null)
        : base(FormatMessage(objectType, objectName, reason), innerException)
    {
        ObjectType = objectType;
        ObjectName = objectName;
        Reason = reason;
        IsEncrypted = isEncrypted;
    }

    public string ObjectType { get; }

    public string ObjectName { get; }

    public string Reason { get; }

    public bool IsEncrypted { get; }

    public string Header => Localizer.CoreText("ScriptFailedHeader", ObjectType, ObjectName);

    public static SmoScriptingException Encrypted(
        SmoObjectFamily family,
        string objectName,
        Exception? innerException = null) =>
        new(
            SmoObjectFamilyMetadata.GetDisplayTypeName(family),
            objectName,
            Localizer.CoreText("ScriptErrorEncrypted"),
            isEncrypted: true,
            innerException);

    public static SmoScriptingException NotFound(SmoObjectFamily family, string objectName) =>
        new(
            SmoObjectFamilyMetadata.GetDisplayTypeName(family),
            objectName,
            Localizer.CoreText("ScriptErrorObjectNotFound"));

    public static SmoScriptingException FromException(
        SmoObjectFamily family,
        string objectName,
        Exception innerException)
    {
        ArgumentNullException.ThrowIfNull(innerException);
        if (innerException is SmoScriptingException existing)
            return existing;

        string typeName = SmoObjectFamilyMetadata.GetDisplayTypeName(family);
        if (ContainsEncryptedReason(innerException))
        {
            return new SmoScriptingException(
                typeName,
                objectName,
                Localizer.CoreText("ScriptErrorEncrypted"),
                isEncrypted: true,
                innerException);
        }

        string reason = GetInnermostMessage(innerException);
        return new SmoScriptingException(typeName, objectName, reason, isEncrypted: false, innerException);
    }

    private static string FormatMessage(string objectType, string objectName, string reason) =>
        string.IsNullOrWhiteSpace(reason)
            ? Localizer.CoreText("ScriptFailedHeader", objectType, objectName)
            : Localizer.CoreText("ScriptFailedWithReason", objectType, objectName, reason);

    private static bool ContainsEncryptedReason(Exception exception)
    {
        for (Exception? current = exception; current != null; current = current.InnerException)
        {
            if (current.Message.Contains("text is encrypted", StringComparison.OrdinalIgnoreCase) ||
                current.Message.Contains("is encrypted", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static string GetInnermostMessage(Exception exception)
    {
        string message = exception.Message;
        for (Exception? current = exception.InnerException; current != null; current = current.InnerException)
        {
            if (!string.IsNullOrWhiteSpace(current.Message))
                message = current.Message;
        }
        return message;
    }
}
