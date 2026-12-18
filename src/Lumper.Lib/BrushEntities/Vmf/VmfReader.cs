namespace Lumper.Lib.BrushEntities.Vmf;

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

/// <summary>
/// Reads VMF (Hammer map) text into a tree of <see cref="VmfNode"/>s, without interpreting any of it.
///
/// The syntax is KeyValues as Hammer writes it:
/// <code>
/// name
/// {
///     "key" "value"
///     child { "key" "value" }
/// }
/// </code>
/// A name followed by <c>{</c> opens a block, a name followed by a quoted string is a keyvalue, so a block and a
/// key can share a name (<c>"solid" "6"</c> next to <c>solid { … }</c>). Names may be quoted or bare; values must be
/// quoted. Quoted strings have no escapes and end at the line: any other character, including tabs and ESC, is
/// kept as is. <c>//</c> outside a string starts a comment. Line endings can be LF or CRLF.
/// </summary>
public static class VmfReader
{
    /// <summary>Parse VMF text.</summary>
    /// <returns>A root node, named "", whose children are the file's top-level blocks</returns>
    /// <exception cref="VmfParseException">The text isn't valid VMF</exception>
    public static VmfNode Parse(string text)
    {
        return new Parser(text).Parse();
    }

    /// <summary>Parse VMF from a stream, as UTF-8 unless it starts with another byte order mark.</summary>
    /// <inheritdoc cref="Parse(string)"/>
    public static VmfNode Parse(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return Parse(reader.ReadToEnd());
    }

    private enum TokenType
    {
        Quoted,
        Bare,
        Open,
        Close,
        End,
    }

    private readonly record struct Token(TokenType Type, string Text, int Line);

    private sealed class Parser(string text)
    {
        private int _pos;
        private int _line = 1;

        public VmfNode Parse()
        {
            // A BOM left in a string that wasn't decoded from a stream
            if (text.StartsWith('﻿'))
                _pos = 1;

            var root = new VmfNode("", 0);
            var open = new Stack<VmfNode>();
            VmfNode current = root;

            while (true)
            {
                Token token = Next();
                switch (token.Type)
                {
                    case TokenType.End:
                        if (open.Count > 0)
                            throw new VmfParseException(current.Line, $"Block '{current.Name}' is never closed");
                        return root;

                    case TokenType.Close:
                        if (open.Count == 0)
                            throw new VmfParseException(token.Line, "'}' without a matching '{'");
                        current = open.Pop();
                        break;

                    case TokenType.Open:
                        throw new VmfParseException(token.Line, "'{' without a block name before it");

                    case TokenType.Quoted:
                    case TokenType.Bare:
                        Token after = Next();
                        if (after.Type == TokenType.Open)
                        {
                            var block = new VmfNode(token.Text, token.Line);
                            current.Children.Add(block);
                            open.Push(current);
                            current = block;
                        }
                        else if (after.Type == TokenType.Quoted)
                        {
                            current.KeyValues.Add(new VmfKeyValue(token.Text, after.Text, token.Line));
                        }
                        else
                        {
                            throw new VmfParseException(
                                after.Line,
                                $"Expected a quoted value or '{{' after '{token.Text}', got {Describe(after)}"
                            );
                        }

                        break;

                    default:
                        throw new InvalidOperationException($"Unexpected token type {token.Type}");
                }
            }
        }

        private static string Describe(Token token)
        {
            return token.Type switch
            {
                TokenType.End => "the end of the file",
                TokenType.Open => "'{'",
                TokenType.Close => "'}'",
                _ => $"'{token.Text}'",
            };
        }

        private Token Next()
        {
            SkipWhitespaceAndComments();
            if (_pos >= text.Length)
                return new Token(TokenType.End, "", _line);

            char c = text[_pos];
            switch (c)
            {
                case '{':
                    _pos++;
                    return new Token(TokenType.Open, "{", _line);
                case '}':
                    _pos++;
                    return new Token(TokenType.Close, "}", _line);
                case '"':
                    return ReadQuoted();
                default:
                    return ReadBare();
            }
        }

        private Token ReadQuoted()
        {
            int start = ++_pos;
            while (_pos < text.Length && text[_pos] != '"')
            {
                if (text[_pos] is '\n' or '\r' && IsLineBreak(_pos))
                    throw new VmfParseException(_line, "Quoted string isn't closed before the end of the line");
                _pos++;
            }

            if (_pos >= text.Length)
                throw new VmfParseException(_line, "Quoted string isn't closed before the end of the file");

            string value = text[start.._pos];
            _pos++;
            return new Token(TokenType.Quoted, value, _line);
        }

        private Token ReadBare()
        {
            int start = _pos;
            while (_pos < text.Length && !char.IsWhiteSpace(text[_pos]) && text[_pos] is not ('{' or '}' or '"'))
                _pos++;

            return new Token(TokenType.Bare, text[start.._pos], _line);
        }

        private void SkipWhitespaceAndComments()
        {
            while (_pos < text.Length)
            {
                char c = text[_pos];
                if (c == '\n')
                {
                    _line++;
                    _pos++;
                }
                else if (char.IsWhiteSpace(c))
                {
                    _pos++;
                }
                else if (c == '/' && _pos + 1 < text.Length && text[_pos + 1] == '/')
                {
                    while (_pos < text.Length && text[_pos] != '\n')
                        _pos++;
                }
                else
                {
                    return;
                }
            }
        }

        // A lone CR isn't a line break, CRLF and LF are
        private bool IsLineBreak(int pos)
        {
            return text[pos] == '\n' || (pos + 1 < text.Length && text[pos + 1] == '\n');
        }
    }
}

/// <summary>VMF text that couldn't be parsed.</summary>
public sealed class VmfParseException(int line, string message) : Exception($"Line {line}: {message}")
{
    /// <summary>1-based line of the problem.</summary>
    public int Line { get; } = line;
}
