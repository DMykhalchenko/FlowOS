using FlowOS.Tools.ContextIndex.Cli.Commands;

if (args.Length == 0 || IsHelpRequest(args))
{
    PrintHelp();
    return args.Length == 0 ? 1 : 0;
}

if (args[0].Equals("menu", StringComparison.OrdinalIgnoreCase))
    return MenuCommand.Execute(args);

if (args[0].Equals("diagram", StringComparison.OrdinalIgnoreCase))
    return args.Length > 1 && args[1].Equals("modules", StringComparison.OrdinalIgnoreCase)
        ? DiagramModulesCommand.Execute(args)
        : DiagramCommand.Execute(args);

var command = string.Join(' ', args.Take(2)).ToLowerInvariant();
return command switch
{
    "index build" => IndexBuildCommand.Execute(args),
    "index validate" => IndexValidateCommand.Execute(args),
    "guide build" => GuideBuildCommand.Execute(args),
    _ => UnknownCommand(command),
};

static bool IsHelpRequest(string[] args)
    => args.Any(a => a is "--help" or "-h" or "help");

static void PrintHelp()
{
    Console.WriteLine("Usage: flowos-context <command> [options]");
    Console.WriteLine();
    Console.WriteLine("Commands:");
    Console.WriteLine("  flowos-context index build    [--root <path>] [--out <path>] [--include <pattern>]... [--exclude <pattern>]...");
    Console.WriteLine("  flowos-context index validate [--index <path>] [--root <path>] [--max-age-days <n>]");
    Console.WriteLine("  flowos-context guide build    [--index <path>] [--out <path>]");
    Console.WriteLine("  flowos-context diagram        (--path <dir> | --module <Name>) [--out <file>] [--title <t>]");
    Console.WriteLine("  flowos-context diagram modules [--root <dir>] [--out <file>] [--title <t>]");
    Console.WriteLine("  flowos-context menu           (interactive; guided front-end over the commands)");
    Console.WriteLine();
    Console.WriteLine("Defaults:");
    Console.WriteLine("  --root        auto-detected from current directory (walks up to find .git)");
    Console.WriteLine("  --out         .tmp/flowos/context-index/flowos-context-index.json  (for index build)");
    Console.WriteLine("  --out         .tmp/flowos/context-index/flowos-context-guide.md    (for guide build)");
    Console.WriteLine("  --index       .tmp/flowos/context-index/flowos-context-index.json");
    Console.WriteLine("  --max-age-days  7");
}

static int UnknownCommand(string command)
{
    Console.Error.WriteLine($"Unknown command: {command}");
    PrintHelp();
    return 1;
}
