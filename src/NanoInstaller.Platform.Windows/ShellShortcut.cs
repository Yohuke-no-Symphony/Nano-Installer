using System.Runtime.InteropServices;

namespace NanoInstaller.Platform.Windows;

internal static unsafe partial class ShellShortcut
{
    private const int GET_PATH = 3;
    private const int GET_ARGUMENTS = 10;
    private const int LOAD = 5;
    private const uint RAW_PATH = 4;
    private const int SET_PATH = 20;
    private const int SET_WORKING_DIRECTORY = 9;
    private const int SET_ARGUMENTS = 11;
    private const int SET_ICON_LOCATION = 17;
    private const int SAVE = 6;
    private const int RELEASE = 2;

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint flags);

    [LibraryImport("ole32.dll")]
    private static partial void CoUninitialize();

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid classId, nint outer, uint context, in Guid interfaceId, out nint instance);

    internal static void Save(string link, string executable, string arguments, string workingDirectory, string? icon, int iconIndex)
    {
        Access((instance, persist) =>
        {
            SetText(instance, SET_PATH, executable);
            SetText(instance, SET_WORKING_DIRECTORY, workingDirectory);
            SetText(instance, SET_ARGUMENTS, arguments);
            if (icon != null)
            {
                var setIcon = (delegate* unmanaged[Stdcall]<nint, char*, int, int>)(*(nint**)instance)[SET_ICON_LOCATION];
                fixed (char* source = icon)
                {
                    Marshal.ThrowExceptionForHR(setIcon(instance, source, iconIndex));
                }
            }
            var save = (delegate* unmanaged[Stdcall]<nint, char*, int, int>)(*(nint**)persist)[SAVE];
            Directory.CreateDirectory(Path.GetDirectoryName(link)!);
            fixed (char* path = link)
            {
                Marshal.ThrowExceptionForHR(save(persist, path, 1));
            }
            return true;
        });
    }

    internal static bool Matches(string link, string executable, string arguments)
    {
        return Access((instance, persist) =>
        {
            var load = (delegate* unmanaged[Stdcall]<nint, char*, uint, int>)(*(nint**)persist)[LOAD];
            var getPath = (delegate* unmanaged[Stdcall]<nint, char*, int, nint, uint, int>)(*(nint**)instance)[GET_PATH];
            var getArguments = (delegate* unmanaged[Stdcall]<nint, char*, int, int>)(*(nint**)instance)[GET_ARGUMENTS];
            var target = new char[32768];
            var parameters = new char[32768];
            fixed (char* file = link, destination = target, args = parameters)
            {
                return load(persist, file, 0) == 0 &&
                    getPath(instance, destination, target.Length, 0, RAW_PATH) == 0 &&
                    getArguments(instance, args, parameters.Length) >= 0 &&
                    string.Equals(new string(destination), executable, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(new string(args), arguments, StringComparison.Ordinal);
            }
        });
    }

    private static bool Access(Func<nint, nint, bool> operation)
    {
        var shellClass = new Guid("00021401-0000-0000-C000-000000000046");
        var shellLink = new Guid("000214F9-0000-0000-C000-000000000046");
        var persistFile = new Guid("0000010B-0000-0000-C000-000000000046");
        var result = CoInitializeEx(0, 0);
        if (result != unchecked((int)0x80010106))
        {
            Marshal.ThrowExceptionForHR(result);
        }
        nint instance = 0;
        nint persist = 0;
        try
        {
            Marshal.ThrowExceptionForHR(CoCreateInstance(in shellClass, 0, 1, in shellLink, out instance));
            var query = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)(*(nint**)instance)[0];
            Marshal.ThrowExceptionForHR(query(instance, &persistFile, &persist));
            return operation(instance, persist);
        }
        finally
        {
            Release(persist);
            Release(instance);
            if (result >= 0)
            {
                CoUninitialize();
            }
        }
    }

    private static void SetText(nint instance, int slot, string value)
    {
        var method = (delegate* unmanaged[Stdcall]<nint, char*, int>)(*(nint**)instance)[slot];
        fixed (char* text = value)
        {
            Marshal.ThrowExceptionForHR(method(instance, text));
        }
    }

    private static void Release(nint instance)
    {
        if (instance != 0)
        {
            var method = (delegate* unmanaged[Stdcall]<nint, uint>)(*(nint**)instance)[RELEASE];
            method(instance);
        }
    }
}
