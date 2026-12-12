using System;
using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Sawczyn.EFDesigner.EFModel
{
   /// <summary>
   /// Applies a line-ending style to generated C# while preserving string values.
   /// </summary>
   public static class CSharpLineEndings
   {
      private static readonly char[] LineBreaks = { '\r', '\n' };
      private static readonly CSharpParseOptions ParseOptions = new CSharpParseOptions(LanguageVersion.Preview);

      /// <summary>
      /// Normalizes source line endings and escapes line breaks embedded in string literals.
      /// </summary>
      public static string Normalize(string content, LineEndingStyle style)
      {
         content = EscapeStringValues(content);
         content = content.Replace("\r\n", "\n").Replace('\r', '\n');
         return style == LineEndingStyle.LF ? content : content.Replace("\n", "\r\n");
      }

      private static string EscapeStringValues(string content)
      {
         if (!content.Contains("@\"") && !content.Contains("@$\"") && !content.Contains("\"\"\""))
            return content;

         var root = CSharpSyntaxTree.ParseText(content, ParseOptions).GetRoot();
         return new EscapeMultilineStrings().Visit(root).ToFullString();
      }

      private sealed class EscapeMultilineStrings : CSharpSyntaxRewriter
      {
         public override SyntaxTrivia VisitTrivia(SyntaxTrivia trivia)
         {
            // A generated file can be compiled with different preprocessor symbols.
            return trivia.IsKind(SyntaxKind.DisabledTextTrivia)
                      ? SyntaxFactory.DisabledText(EscapeStringValues(trivia.ToFullString()))
                      : base.VisitTrivia(trivia);
         }

         public override SyntaxNode VisitLiteralExpression(LiteralExpressionSyntax node)
         {
            var visited = (LiteralExpressionSyntax)base.VisitLiteralExpression(node);
            if (!(node.Token.Value is string value) || node.Token.Text.IndexOfAny(LineBreaks) < 0 || node.ContainsDiagnostics)
               return visited;

            string literal = SymbolDisplay.FormatLiteral(value, quote: true);
            if (node.Token.Text.EndsWith("u8", StringComparison.Ordinal))
               literal += "u8";

            return SyntaxFactory.ParseExpression(literal, options: ParseOptions).WithTriviaFrom(visited);
         }

         public override SyntaxNode VisitInterpolatedStringExpression(InterpolatedStringExpressionSyntax node)
         {
            var visited = (InterpolatedStringExpressionSyntax)base.VisitInterpolatedStringExpression(node);
            bool raw = node.StringStartToken.IsKind(SyntaxKind.InterpolatedMultiLineRawStringStartToken);
            if ((!raw && !node.StringStartToken.IsKind(SyntaxKind.InterpolatedVerbatimStringStartToken))
                || node.ContainsDiagnostics || node.ToString().IndexOfAny(LineBreaks) < 0)
               return visited;

            var literal = new StringBuilder("$\"");
            foreach (InterpolatedStringContentSyntax part in visited.Contents)
            {
               if (part is InterpolatedStringTextSyntax text)
               {
                  string value = text.TextToken.ValueText;
                  if (raw)
                     value = value.Replace("{", "{{").Replace("}", "}}");

                  literal.Append(SymbolDisplay.FormatLiteral(value, quote: false));
               }
               else if (part is InterpolationSyntax hole)
               {
                  // Regular interpolations supported newlines in expressions starting with C# 11.
                  if (!raw)
                     hole = hole.ReplaceTrivia(hole.DescendantTrivia(), (original, _) => InlineTrivia(original));

                  literal.Append('{')
                         .Append(hole.OpenBraceToken.TrailingTrivia.ToFullString())
                         .Append(hole.Expression.ToFullString())
                         .Append(hole.AlignmentClause?.ToFullString());

                  if (hole.FormatClause != null)
                  {
                     string format = SymbolDisplay.FormatLiteral(hole.FormatClause.FormatStringToken.ValueText, quote: false);
                     literal.Append(hole.FormatClause.ColonToken.ToFullString())
                            .Append(format.Replace("{", "\\u007b").Replace("}", "\\u007d"));
                  }

                  literal.Append(hole.CloseBraceToken.LeadingTrivia.ToFullString()).Append('}');
               }
            }

            literal.Append('"');
            return SyntaxFactory.ParseExpression(literal.ToString(), options: ParseOptions).WithTriviaFrom(visited);
         }

         private static SyntaxTrivia InlineTrivia(SyntaxTrivia trivia)
         {
            switch (trivia.Kind())
            {
               case SyntaxKind.EndOfLineTrivia:
                  return SyntaxFactory.Space;

               case SyntaxKind.SingleLineCommentTrivia:
                  return SyntaxFactory.Comment("/*" + trivia.ToFullString().Substring(2).Replace("*/", "* /") + "*/");

               case SyntaxKind.MultiLineCommentTrivia:
                  return SyntaxFactory.Comment(trivia.ToFullString().Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' '));

               default:
                  return trivia;
            }
         }
      }
   }
}
