<img src="assets/logo/lume-icone.svg" alt="Logo do Lume" width="96">

# Lume

Aplicativo de desktop para macOS e Windows que converte PDF em EPUB, permite ler e
editar o livro por blocos e salva o resultado onde você escolher. Funciona sem
internet e nenhum arquivo sai do computador.

## Situação

Primeira versão das fases 1 a 4, testada no **Windows** com PDFs de teste.
Há instalador para Windows (fase 5). O do Mac ficou para depois e o app ainda não foi testado nele.

## Instalar no Windows

Gere o instalador no seu computador (não usa o GitHub Actions):

```
powershell -ExecutionPolicy Bypass -File build\instalador-windows.ps1
```

O arquivo sai em `dist\instalador\Lume-Setup-<versão>.exe`. É um assistente comum do Windows
(feito com [Inno Setup](https://jrsoftware.org/isinfo.php), que o script baixa para dentro de `dist\`):
escolhe a pasta, cria atalhos e leva o .NET junto. Para remover: Configurações → Aplicativos → Lume.
Ao desinstalar, ele pergunta se apaga também os seus dados (`%LOCALAPPDATA%\Lume`); o padrão é manter.

Como o instalador não é assinado, em outro computador o Windows pode mostrar "O Windows protegeu o
computador": clique em Mais informações → Executar assim mesmo.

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

Abrir um livro mostra a página, com um painel ao lado: **Editar texto**, **Capa e dados**,
**Salvar** e **Enviar ao Kindle**. Não há ordem obrigatória.

- **PDF:** escolha ou arraste o arquivo, desmarque as páginas que não fazem parte do livro e
  clique em Converter. PDF com senha pede a senha.
- **Editar texto:** clique num bloco. Arraste pelo nome do tipo ("Parágrafo") para mover.
  `**negrito**`, `*itálico*` e `[^1]` (chamada de nota) aparecem ao editar.
- **Sugestões de revisão:** no canto inferior esquerdo da edição. O que é duvidoso só muda se
  você aceitar. Defeitos repetidos no livro todo já vêm corrigidos, cada um com **Desfazer**.
- **EPUB:** dá para salvar uma cópia ou por cima do original; neste caso o Lume guarda antes o
  arquivo antigo em `%LOCALAPPDATA%\Lume\originais`. Se só a capa e os dados mudaram, o texto
  e a aparência do livro ficam como estavam.

A leitura ocupa a janela, com uma ou duas páginas, sumário e tela cheia (F11). Em **Aa** há fundo
claro, sépia, cinza, escuro ou preto, filtro de luz azul, brilho, fonte, tamanho, espaçamentos,
margens e largura da coluna.

No leitor há busca no livro (sem diferenciar acentos), marcadores, e cada livro reabre onde
você parou.

**Enviar ao Kindle** guarda uma lista dos seus aparelhos (nome e e-mail de cada um) e oferece:

- abrir o Gmail ou o programa de e-mail já endereçado, para você anexar o arquivo;
- ou enviar direto pelo Lume (opcional), com o seu Gmail e uma
  [senha de app](https://myaccount.google.com/apppasswords), que fica cifrada neste computador.

O e-mail de origem precisa estar na lista de aprovados da sua conta da Amazon.

Para testar sem tocar nos seus livros, aponte a variável `LUME_DADOS` para outra pasta.

## Limites conhecidos

- As regras de conversão foram testadas com PDFs sintéticos; livros reais podem precisar de ajustes.
- PDF escaneado (só imagens) não é convertido.
- A conferência do EPUB é a do próprio Lume. O `epubcheck` oficial ainda não foi rodado.
- Remover uma página depois da conversão esconde os blocos que *começam* nela.
- Ao mudar o texto de um EPUB de outra origem, CSS, fontes, tabelas e listas não são mantidos
  (o app avisa na hora de salvar).
- DRM não é removido.

## Estrutura

| Pasta | Conteúdo |
|---|---|
| `src/Lume.Core` | Conversão, EPUB, edição e projetos, sem interface |
| `src/Lume.App` | Interface em Avalonia (MVVM) |
| `tests/Lume.Tests` | Testes (xUnit) |

Pacotes: Avalonia, Avalonia.Controls.WebView, CommunityToolkit.Mvvm, PDFtoImage (MIT) e
PdfPig (Apache-2.0). O instalador é feito com Inno Setup.

## Documentos

[Requisitos](docs/requisitos.md) · [Plano](docs/plano.md) · [Design](docs/design.md) · [Telas](docs/telas/)

## Privacidade

O Lume não usa a internet, a não ser quando você pede o envio ao Kindle.
Repositório privado. PDFs, EPUBs e capas de livros nunca entram no Git.
