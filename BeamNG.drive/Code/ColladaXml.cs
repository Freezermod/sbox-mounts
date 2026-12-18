using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;

namespace BeamNG;

// Mount projects use a small XML reader like the one in Overgrowth. Collada only needs
// elements, attributes, and text, with no external entities or document types.
internal sealed class ColladaXml( string name )
{
	readonly Dictionary<string, string> attributes = new( StringComparer.Ordinal );
	readonly List<ColladaXml> children = [];
	readonly string qualifiedName = name;
	public string Name => Local( qualifiedName );
	public string Value { get; private set; } = "";
	public string Attribute( string key ) => attributes.GetValueOrDefault( key );
	public int AttributeInt( string key, int fallback ) => int.TryParse( Attribute( key ), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value ) ? value : fallback;
	public ColladaXml Element( string key ) => children.FirstOrDefault( element => element.Name == key );
	public IEnumerable<ColladaXml> Elements( string key ) => children.Where( element => element.Name == key );
	public IEnumerable<ColladaXml> Elements() => children;

	public IEnumerable<ColladaXml> Descendants( string key )
	{
		foreach ( var child in children )
		{
			if ( child.Name == key ) yield return child;
			foreach ( var descendant in child.Descendants( key ) ) yield return descendant;
		}
	}

	public static ColladaXml Read( Stream source )
	{
		using var reader = new StreamReader( source );
		var text = reader.ReadToEnd();
		var root = new ColladaXml( "" );
		var stack = new Stack<ColladaXml>();
		stack.Push( root );
		var i = 0;
		while ( i < text.Length )
		{
			if ( text[i] != '<' )
			{
				var end = text.IndexOf( '<', i );
				if ( end < 0 ) end = text.Length;
				var content = text.AsSpan( i, end - i );
				if ( !content.Trim().IsEmpty ) stack.Peek().Value += Decode( content );
				i = end;
				continue;
			}
			if ( At( "<!--" ) ) { i = End( "-->", i + 4 ) + 3; continue; }
			if ( At( "<?" ) ) { i = End( "?>", i + 2 ) + 2; continue; }
			if ( At( "<![CDATA[" ) )
			{
				i += 9;
				int end = End( "]]>", i );
				stack.Peek().Value += text[i..end];
				i = end + 3;
				continue;
			}
			if ( At( "<!" ) ) throw new InvalidDataException( "Unsupported declaration in Collada XML." );
			i++;
			if ( i < text.Length && text[i] == '/' )
			{
				i++;
				var closing = ReadName();
				Space();
				if ( stack.Count <= 1 || stack.Pop().qualifiedName != closing || i >= text.Length || text[i++] != '>' )
					throw new InvalidDataException( $"Invalid Collada closing tag {closing}." );
				continue;
			}
			var node = new ColladaXml( ReadName() );
			stack.Peek().children.Add( node );
			while ( true )
			{
				Space();
				if ( i >= text.Length ) throw new InvalidDataException( "Unterminated Collada element." );
				if ( At( "/>" ) ) { i += 2; break; }
				if ( text[i] == '>' )
				{
					if ( stack.Count > 128 ) throw new InvalidDataException( "Collada elements are nested too deeply." );
					i++;
					stack.Push( node );
					break;
				}
				var key = ReadName();
				Space();
				if ( i >= text.Length || text[i++] != '=' ) throw new InvalidDataException( $"Missing value for Collada attribute {key}." );
				Space();
				if ( i >= text.Length || text[i] is not ('\'' or '"') ) throw new InvalidDataException( $"Missing quote for Collada attribute {key}." );
				var end = text.IndexOf( text[i++], i );
				if ( end < 0 ) throw new InvalidDataException( $"Unterminated Collada attribute {key}." );
				node.attributes[Local( key )] = Decode( text.AsSpan( i, end - i ) );
				i = end + 1;
			}
		}
		if ( stack.Count != 1 || root.children.Count != 1 ) throw new InvalidDataException( "Incomplete Collada document." );
		return root.children[0];

		bool At( string token ) => text.AsSpan( i ).StartsWith( token, StringComparison.Ordinal );
		void Space() { while ( i < text.Length && char.IsWhiteSpace( text[i] ) ) i++; }
		int End( string token, int start ) => text.IndexOf( token, start, StringComparison.Ordinal ) is int end && end >= 0
			? end : throw new InvalidDataException( $"Unterminated Collada XML section at {start}." );
		string ReadName()
		{
			var start = i;
			while ( i < text.Length && !char.IsWhiteSpace( text[i] ) && text[i] is not ('/' or '>' or '=' or '<') ) i++;
			return i > start ? text[start..i] : throw new InvalidDataException( $"Missing XML name at {i}." );
		}
	}

	static string Local( string value ) => value[(value.LastIndexOf( ':' ) + 1)..];
	static string Decode( ReadOnlySpan<char> value ) => value.Contains( '&' ) ? WebUtility.HtmlDecode( value.ToString() ) : value.ToString();
}
