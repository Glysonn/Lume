<img src="assets/logo/lume-icone.svg" alt="Logo do Lume" width="96">

# Lume

Aplicativo de desktop para macOS e Windows que converte PDF em EPUB, permite ler e
editar o livro por blocos e salva o resultado onde você escolher. Funciona sem
internet e nenhum arquivo sai do computador.

## Situação

Primeira versão das fases 1 a 4, testada no **Windows** com PDFs de teste.
Ainda não há instalador (fase 5) e o app não foi testado no Mac.

## Rodar

Precisa do [SDK do .NET 10](https://dotnet.microsoft.com/download). No Windows 10,
o leitor também precisa do WebView2 (o Windows 11 já traz).

```
git clone https://github.com/Glysonn/Lume.git
cd Lume
dotnet run --project src/Lume.App
```

Testes:

```
dotnet test
```

## Usar

1. **Converter um PDF**: escolha ou arraste o arquivo, desmarque páginas que não fazem parte
   do livro e clique em Converter. PDF com senha pede a senha.
2. **Organizar**: clique num bloco para editar. Arraste pelo nome do tipo ("Parágrafo") para mover.
   `**negrito**`, `*itálico*` e `[^1]` (chamada de nota) aparecem ao editar.
3. **Sugestões de revisão**: no canto inferior esquerdo. Nada muda sem você aceitar.
4. **Estilo**: capa, dados do livro e aparência do texto.
5. **Exportar**: Salvar como. O livro é conferido depois de salvo.

Para um EPUB pronto, use **Abrir EPUB ou projeto** e escolha entre editar o texto ou
só a capa e os dados (neste caso o texto não muda e o padrão é salvar uma cópia).

## Limites conhecidos

- As regras de conversão foram testadas com PDFs sintéticos; livros reais podem precisar de ajustes.
- PDF escaneado (só imagens) não é convertido.
- A conferência do EPUB é a do próprio Lume. O `epubcheck` oficial ainda não foi rodado.
- Remover uma página depois da conversão esconde os blocos que *começam* nela.
- Ao editar o texto de um EPUB de outra origem, CSS, fontes, tabelas e listas não são mantidos
  (o app avisa antes).
- DRM não é removido.

## Estrutura

| Pasta | Conteúdo |
|---|---|
| `src/Lume.Core` | Conversão, EPUB, edição e projetos, sem interface |
| `src/Lume.App` | Interface em Avalonia (MVVM) |
| `tests/Lume.Tests` | Testes (xUnit) |

Pacotes: Avalonia, Avalonia.Controls.WebView, CommunityToolkit.Mvvm, PDFtoImage (MIT) e
PdfPig (Apache-2.0).

## Documentos

[Requisitos](docs/requisitos.md) · [Plano](docs/plano.md) · [Design](docs/design.md) · [Telas](docs/telas/)

## Privacidade

Repositório privado. PDFs, EPUBs e capas de livros nunca entram no Git.
