namespace Tsdm.Core;

public sealed record StartupArguments(IReadOnlyList<string> Files, ConnectionProfile? Connection,
    bool ShowHelp, string[] LogArguments)
{
    public static StartupArguments Parse(string[] args)
    {
        var files = new List<string>();
        string? server = null;
        string? login = null;
        string? database = null;
        ConnectionAuthentication? authentication = null;
        var help = false;
        string[] logArguments = [];

        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            switch (argument.ToUpperInvariant())
            {
                case "-S":
                    server = ReadValue();
                    break;
                case "-U":
                    login = ReadValue();
                    break;
                case "-D":
                    database = ReadValue();
                    break;
                case "-A":
                    authentication = ReadValue().ToUpperInvariant() switch
                    {
                        "SQLPASSWORD" => ConnectionAuthentication.SqlLogin,
                        "KERBEROS" => ConnectionAuthentication.Kerberos,
                        "ENTRAINTERACTIVE" => ConnectionAuthentication.EntraMfa,
                        _ => throw new ArgumentException(Localizer.CoreText("StartupInvalidAuthentication"))
                    };
                    break;
                case "-?":
                case "--HELP":
                    help = true;
                    break;
                case "-NOSPLASH":
                    // TSDM does not show a splash screen.
                    break;
                case "-LOG":
                    logArguments = args[index..];
                    index = args.Length;
                    break;
                default:
                    if (argument.StartsWith('-'))
                        throw new ArgumentException(Localizer.CoreText("StartupUnknownArgument"));
                    // A desktop launcher passes each selected file whole (SH-001 §10), so an existing
                    // file keeps its commas; other arguments are comma-separated lists.
                    if (File.Exists(argument))
                        files.Add(argument);
                    else
                        files.AddRange(argument.Split(',', StringSplitOptions.RemoveEmptyEntries));
                    break;
            }

            string ReadValue()
            {
                if (++index >= args.Length || string.IsNullOrWhiteSpace(args[index]) || args[index].StartsWith('-'))
                    throw new ArgumentException(Localizer.CoreText("StartupMissingArgumentValue", argument));
                return args[index];
            }
        }

        var hasConnection = server != null || login != null || database != null || authentication != null;
        var profile = hasConnection
            ? new ConnectionProfile(server ?? "", login ?? "")
            {
                Authentication = authentication ?? (login == null ? ConnectionAuthentication.Kerberos : ConnectionAuthentication.SqlLogin),
                Database = ConnectionProfile.NormalizeDatabase(database)
            }
            : null;
        return new StartupArguments(files.AsReadOnly(), profile, help, logArguments);
    }
}
