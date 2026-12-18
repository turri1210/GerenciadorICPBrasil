namespace GerenciadorIcpBrasil.Models;

internal sealed record ReleaseHistoryEntry(string Version, IReadOnlyList<string> Changes);

internal static class ReleaseHistory
{
    // Only published releases; newest first. Keep the first entries concise for the Home.
    internal static IReadOnlyList<ReleaseHistoryEntry> Entries { get; } =
    [
        new("1.2.29",
        [
            "O instalador encerra o Leitor A3 legado e remove arquivos de instalações antigas antes da migração.",
            "O Gerenciador também reconhece o Leitor A3 legado instalado nas pastas do usuário.",
        ]),
        new("1.2.28",
        [
            "O Gerenciador verifica o certificado do Biometric ao abrir e só oferece a instalação quando você escolhe corrigir.",
            "A busca continua encontrando o conteúdo dos módulos. Os termos adicionais agora são mantidos no código, sem botão de edição.",
        ]),
        new("1.2.26",
        [
            "A busca passou a encontrar nomes de programas, links e itens de auditoria, além dos nomes dos módulos.",
            "O botão Buscar atualização passou a ficar sempre visível na aba Sobre.",
            "O atualizador ganhou instalação silenciosa, alternativa interativa e reabertura após a instalação silenciosa bem-sucedida.",
            "Foi incluída a correção do certificado do Biometric para o usuário atual quando a licença é detectada.",
        ]),
        new("1.2.25",
        [
            "Melhorias na inicialização, no encerramento do Gerenciador e na aba Sobre.",
            "Ajustes no fluxo de atualização e na migração da distribuição para o GitHub.",
        ]),
        new("1.2.21",
        [
            "A geração do instalador passou a usar o Inno Setup já disponível no ambiente de compilação.",
        ]),
    ];

    internal static string Highlights => string.Join("\n", Entries[0].Changes.Take(2).Select(change => $"• {change}"));
}
