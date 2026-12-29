using System;
using System.Linq;
using System.Runtime.InteropServices;

namespace SnipTranslate;

// Local AI returns a scene and translation but no source language. Ask the Windows
// Extended Linguistic Services detector only when the user requests pronunciation.
internal static class LanguageDetection
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Options
    {
        public nuint Size;
        public nint Category, InputLanguage, OutputLanguage, InputScript, OutputScript, InputType, OutputType, Service;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Results
    {
        public nuint Size;
        public nint Ranges;
        public uint Count;
        public nint ServiceData;
        public uint ServiceSize;
        public nint CallerData;
        public uint CallerSize;
        public nint Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Range
    {
        public uint Start, End;
        public nint Description;
        public uint DescriptionLength;
        public nint Data;
        public uint Bytes;
    }

    [DllImport("elscore.dll")]
    private static extern int MappingGetServices(ref Options options, out nint services, out uint count);
    [DllImport("elscore.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MappingRecognizeText(nint service, string text, int length, int index, nint options, ref Results results);
    [DllImport("elscore.dll")]
    private static extern int MappingFreePropertyBag(ref Results results);
    [DllImport("elscore.dll")]
    private static extern int MappingFreeServices(nint services);

    internal static string? Detect(string text)
    {
        var detector = GCHandle.Alloc(new Guid("CF7E00B1-909B-4D95-A8F4-611F7C377702"), GCHandleType.Pinned);
        nint services = 0;
        try
        {
            var options = new Options { Size = (nuint)Marshal.SizeOf<Options>(), Service = detector.AddrOfPinnedObject() };
            if (MappingGetServices(ref options, out services, out uint count) < 0 || count == 0) return null;
            var results = new Results { Size = (nuint)Marshal.SizeOf<Results>() };
            if (MappingRecognizeText(services, text, Math.Min(text.Length, 2048), 0, 0, ref results) < 0) return null;
            try
            {
                if (results.Count == 0) return null;
                var range = Marshal.PtrToStructure<Range>(results.Ranges);
                string? code = Marshal.PtrToStringUni(range.Data);
                return LangOption.Sources.FirstOrDefault(l => l.Code == code)?.Code;
            }
            finally { MappingFreePropertyBag(ref results); }
        }
        catch (DllNotFoundException) { return null; }
        finally
        {
            if (services != 0) MappingFreeServices(services);
            detector.Free();
        }
    }
}
