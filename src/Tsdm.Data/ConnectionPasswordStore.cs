using System.Runtime.InteropServices;
using Tsdm.Core;

namespace Tsdm.Data;

public readonly record struct ConnectionPasswordKey(string Server, ConnectionAuthentication Authentication, string Login)
{
    public static ConnectionPasswordKey Create(string server, ConnectionAuthentication authentication, string login) =>
        new(server.Trim().ToUpperInvariant(), authentication, login);
}

public interface IConnectionPasswordStore
{
    Task<bool> IsAvailableAsync();
    Task<string?> ReadAsync(ConnectionPasswordKey key, CancellationToken cancellationToken);
    Task<bool> SaveAsync(ConnectionPasswordKey key, string? password, string label,
        CancellationToken cancellationToken = default);
}

public sealed class SecretServicePasswordStore : IConnectionPasswordStore
{
    private const string Secret = "libsecret-1.so.0";
    private const string Glib = "libglib-2.0.so.0";
    private const string Gio = "libgio-2.0.so.0";
    private const string GObject = "libgobject-2.0.so.0";

    public Task<bool> IsAvailableAsync() => Run(false, default, cancellable =>
    {
        var service = secret_service_get_sync(0, cancellable, out var error);
        FreeError(error);
        if (service == 0)
            return false;

        g_object_unref(service);
        return true;
    });

    public Task<string?> ReadAsync(ConnectionPasswordKey key, CancellationToken cancellationToken) =>
        Run<string?>(null, cancellationToken, cancellable => WithAttributes(key, attributes =>
        {
            var value = secret_password_lookupv_sync(0, attributes, cancellable, out var error);
            FreeError(error);
            try
            {
                return Marshal.PtrToStringUTF8(value);
            }
            finally
            {
                if (value != 0)
                    secret_password_free(value);
            }
        }));

    public Task<bool> SaveAsync(ConnectionPasswordKey key, string? password, string label,
        CancellationToken cancellationToken = default) =>
        Run(false, cancellationToken, cancellable => WithAttributes(key, attributes =>
        {
            if (password is null)
            {
                secret_password_clearv_sync(0, attributes, cancellable, out var clearError);
                var succeeded = clearError == 0;
                FreeError(clearError);
                return succeeded;
            }

            if (password.Contains('\0', StringComparison.Ordinal))
                return false;

            var stored = secret_password_storev_sync(0, attributes, 0, label, password, cancellable, out var error);
            FreeError(error);
            return stored != 0;
        }));

    private static Task<T> Run<T>(T fallback, CancellationToken token, Func<nint, T> operation) => Task.Run(() =>
    {
        if (!OperatingSystem.IsLinux() || token.IsCancellationRequested)
            return fallback;

        try
        {
            var cancellable = g_cancellable_new();
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(30));
                using var registration = deadline.Token.Register(() => g_cancellable_cancel(cancellable));
                return operation(cancellable);
            }
            finally
            {
                g_object_unref(cancellable);
            }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return fallback;
        }
    });

    private static T WithAttributes<T>(ConnectionPasswordKey key, Func<nint, T> operation)
    {
        // libsecret compares UTF-8 attribute keys by value. The table owns both strings.
        var glib = NativeLibrary.Load(Glib);
        try
        {
            var free = NativeLibrary.GetExport(glib, "g_free");
            var attributes = g_hash_table_new_full(NativeLibrary.GetExport(glib, "g_str_hash"),
                NativeLibrary.GetExport(glib, "g_str_equal"), free, free);
            try
            {
                Add("application", "com.tsdm.ConnectionPassword");
                Add("server", key.Server);
                Add("authentication", key.Authentication.ToString());
                Add("login", key.Login);
                return operation(attributes);
            }
            finally
            {
                g_hash_table_unref(attributes);
            }

            void Add(string name, string value) => g_hash_table_insert(attributes, g_strdup(name), g_strdup(value));
        }
        finally
        {
            NativeLibrary.Free(glib);
        }
    }

    private static void FreeError(nint error)
    {
        if (error != 0)
            g_error_free(error);
    }

    [DllImport(Secret)]
    private static extern nint secret_service_get_sync(int flags, nint cancellable, out nint error);

    [DllImport(Secret)]
    private static extern nint secret_password_lookupv_sync(nint schema, nint attributes, nint cancellable, out nint error);

    [DllImport(Secret)]
    private static extern int secret_password_storev_sync(nint schema, nint attributes, nint collection,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string label, [MarshalAs(UnmanagedType.LPUTF8Str)] string password,
        nint cancellable, out nint error);

    [DllImport(Secret)]
    private static extern int secret_password_clearv_sync(nint schema, nint attributes, nint cancellable, out nint error);

    [DllImport(Secret)]
    private static extern void secret_password_free(nint password);

    [DllImport(Gio)]
    private static extern nint g_cancellable_new();

    [DllImport(Gio)]
    private static extern void g_cancellable_cancel(nint cancellable);

    [DllImport(GObject)]
    private static extern void g_object_unref(nint instance);

    [DllImport(Glib)]
    private static extern void g_error_free(nint error);

    [DllImport(Glib)]
    private static extern nint g_strdup([MarshalAs(UnmanagedType.LPUTF8Str)] string value);

    [DllImport(Glib)]
    private static extern nint g_hash_table_new_full(nint hash, nint equal, nint freeKey, nint freeValue);

    [DllImport(Glib)]
    private static extern int g_hash_table_insert(nint table, nint key, nint value);

    [DllImport(Glib)]
    private static extern void g_hash_table_unref(nint table);
}
