using System;
using System.Text;

public sealed class TypedTextDecoder
{
    TextDecoderState state = new(Encoding.UTF8, stripBom: true);

    private TypedTextDecoder() { }

    public static TypedTextDecoder CreateUtf8() => new();
    public static string DecodeBytes(TypedTextDecoder decoder, byte[] bytes, bool stream) =>
        decoder.state.Decode(bytes, stream);
    public static string DecodeView(TypedTextDecoder decoder, ArraySegment<byte> bytes, bool stream) =>
        decoder.state.Decode(bytes.AsSpan(), stream);
    public static string DecodeEmpty(TypedTextDecoder decoder, bool stream) =>
        decoder.state.Decode(ReadOnlySpan<byte>.Empty, stream);
}

internal struct TextDecoderState(Encoding encoding, bool stripBom)
{
    Decoder decoder;
    bool streaming, bomSeen;

    internal string Decode(ReadOnlySpan<byte> bytes, bool stream)
    {
        bool resume = streaming;
        if (!resume) bomSeen = false;
        streaming = stream;
        string text;
        try
        {
            if (!resume && !stream) text = encoding.GetString(bytes);
            else
            {
                if (!resume) decoder = encoding.GetDecoder();
                var chars = new char[checked(encoding.GetMaxCharCount(bytes.Length) + 2)];
                int count = decoder.GetChars(bytes, chars, !stream);
                text = new string(chars, 0, count);
            }
        }
        catch (DecoderFallbackException error) { throw new InvalidOperationException("Encoded data is invalid", error); }
        if (!bomSeen && text.Length != 0)
        {
            bomSeen = true;
            if (stripBom && text[0] == '\ufeff') return text[1..];
        }
        return text;
    }
}
