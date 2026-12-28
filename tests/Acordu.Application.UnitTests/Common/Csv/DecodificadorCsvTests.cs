using System.Text;
using Acordu.Application.Common;
using Acordu.Application.Common.Csv;

namespace Acordu.Application.UnitTests.Common.Csv;

/// <summary>Codificação do arquivo e o que não é CSV (design do F21, D5 e §1.4).</summary>
public sealed class DecodificadorCsvTests
{
    private static readonly Encoding Windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    [Theory] // F21-06
    [InlineData("Nome;Observações\r\nPão de Açúcar;“Promoção” – R$ 10 ou € 2…")]
    [InlineData("Nome\r\nJosé")]
    public void Ler_Utf8ComESemBomEWindows1252_MesmoTexto(string texto)
    {
        DecodificadorCsv.Ler(Encoding.UTF8.GetBytes(texto)).Should().Be(texto);
        DecodificadorCsv.Ler([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(texto)]).Should().Be(texto);
        DecodificadorCsv.Ler(Windows1252.GetBytes(texto)).Should().Be(texto);
    }

    public static TheoryData<string, byte[]> NaoSaoCsv => new()
    {
        { "xlsx", [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x06, 0x00] },
        { "zip sem nulo no começo", [0x50, 0x4B, 0x03, 0x04, .. "Nome;Documento"u8] },
        { "xls", [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0x00] },
        { "png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A] },
        { "jpeg", [0xFF, 0xD8, 0xFF, 0xE0] },
        { "pdf", [.. "%PDF-1.7\nNome;Documento"u8] },
        { "utf-16", [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("Nome\r\nAna")] },
        { "nulo no fim", [.. "Nome\r\nAna"u8, 0x00] },
        { "controle", [.. "Nome\r\nAna"u8, 0x07] },
        { "U+FFFE em UTF-8", Encoding.UTF8.GetBytes("Nome\uFFFE\r\nAna") },
        { "byte sem uso no 1252", [.. "Nome\r\nAna"u8, 0x81] },
    };

    [Theory] // F21-12
    [MemberData(nameof(NaoSaoCsv))]
    public void Ler_NaoECsv_Nulo(string caso, byte[] conteudo) =>
        DecodificadorCsv.Ler(conteudo).Should().BeNull(caso);

    [Theory] // raros, mas não fazem a ChaveDeNome lançar: não são motivo de recusa
    [InlineData("Padaria 🥖")]
    [InlineData("👩\u200D🍳 Ana")]
    [InlineData("\uE000 área privada")]
    [InlineData("\uFFFF \uFDD0 \uFDEF \U0001FFFE \U0010FFFF")]
    public void Ler_CaracteresRaros_Aceitos(string texto) =>
        DecodificadorCsv.Ler(Encoding.UTF8.GetBytes(texto)).Should().Be(texto);

    [Fact] // todo o Unicode: o que o decodificador aceita, a ChaveDeNome compara sem lançar
    public void Ler_TodosOsCaracteresAceitos_ChaveDeNomeNaoLanca()
    {
        var aceitos = Enumerable.Range(0, 0x110000).Where(Rune.IsValid).Select(c => new Rune(c).ToString())
            .Where(c => c != "\uFFFE" && (!char.IsControl(c[0]) || c is "\t" or "\r" or "\n"));
        var texto = DecodificadorCsv.Ler(Encoding.UTF8.GetBytes("Nome" + string.Concat(aceitos)));

        texto.Should().NotBeNull();
        FluentActions.Invoking(() => ChaveDeNome.De(texto)).Should().NotThrow();
    }
}
