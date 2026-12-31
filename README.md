<img src="assets/logo/lume-icone.svg" alt="Logo do Lume" width="96">

# Lume

Converta PDF em EPUB, edite o livro, leia com conforto e mande para o Kindle. Tudo no seu
computador, sem conta, sem anúncios e sem telemetria.

## Baixar e instalar (Windows 10 e 11)

1. Abra a página da [versão mais recente](https://github.com/Glysonn/Lume/releases/latest).
2. Baixe o arquivo `Lume-Setup-<versão>.exe` (cerca de 27 MB).
3. Execute e siga o assistente. Não precisa instalar mais nada.

Como o instalador não é assinado, o Windows pode mostrar "O Windows protegeu o computador":
clique em **Mais informações → Executar assim mesmo**. No Windows 10, o leitor precisa do
[WebView2](https://developer.microsoft.com/microsoft-edge/webview2/) (o Windows 11 já traz).

Para remover: Configurações → Aplicativos → Lume. O desinstalador pergunta se apaga também os
seus dados (`%LOCALAPPDATA%\Lume`: ajustes, marcadores e cópias de segurança); o padrão é manter.
A biblioteca, em `Documentos\Biblioteca Lume`, fica de qualquer jeito.

Ainda não há versão para Mac.

## Usar

A tela inicial é a sua estante, com a capa, o título, o autor e quanto você já leu de cada livro.
Dá para buscar (sem diferenciar acentos) e ordenar por lidos por último, título ou autor.

- **Converter PDF…**, **Adicionar EPUB…** ou arraste o arquivo para a janela. Todo livro aberto
  entra na biblioteca; o PDF, quando a conversão termina.
- O Lume guarda uma cópia de cada livro em `Documentos\Biblioteca Lume`, uma pasta por livro. O seu
  arquivo continua onde estava, sem mudanças. O mesmo arquivo não entra duas vezes.
- Em **Opções** (ou no botão direito) há **Abrir**, **Mostrar a cópia na pasta** e **Remover da
  biblioteca…**, que manda a pasta do livro para a Lixeira.
- Quem já usava o Lume encontra na estante os livros recentes e os projetos de antes.

Abrir um livro mostra a página, com um painel ao lado: **Editar texto**, **Capa e dados**,
**Salvar** e **Enviar ao Kindle**. Não há ordem obrigatória.

- **PDF:** escolha ou arraste o arquivo, desmarque as páginas que não fazem parte do livro e
  clique em Converter. PDF com senha pede a senha.
- **Editar texto:** clique num bloco. Arraste pelo nome do tipo ("Parágrafo") para mover.
  `**negrito**`, `*itálico*` e `[^1]` (chamada de nota) aparecem ao editar.
- **Sugestões de revisão:** no canto inferior esquerdo da edição. O que é duvidoso só muda se
  você aceitar. Defeitos repetidos no livro todo já vêm corrigidos, cada um com **Desfazer**.
- **EPUB:** dá para salvar uma cópia ou por cima do arquivo de onde o livro veio, se ele ainda
  estiver lá; neste caso o Lume guarda antes o arquivo antigo em `%LOCALAPPDATA%\Lume\originais`. Se só a capa e os dados mudaram, o texto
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

Para testar sem tocar nos seus livros, aponte a variável `LUME_DADOS` para outra pasta: os dados e
a biblioteca passam a ficar dentro dela.

## Limites conhecidos

- As regras de conversão foram testadas com PDFs sintéticos; livros reais podem precisar de ajustes.
- PDF escaneado (só imagens) não é convertido.
- A conferência do EPUB é a do próprio Lume. O `epubcheck` oficial ainda não foi rodado.
- Remover uma página depois da conversão esconde os blocos que *começam* nela.
- Ao mudar o texto de um EPUB de outra origem, CSS, fontes, tabelas e listas não são mantidos
  (o app avisa na hora de salvar).
- DRM não é removido.

## Compilar a partir do código

Precisa do [SDK do .NET 10](https://dotnet.microsoft.com/download).

```
git clone https://github.com/Glysonn/Lume.git
cd Lume
dotnet run --project src/Lume.App
dotnet test
```

Para gerar o instalador (o script baixa o [Inno Setup](https://jrsoftware.org/isinfo.php) para
dentro de `dist\`):

```
powershell -ExecutionPolicy Bypass -File build\instalador-windows.ps1
```

| Pasta | Conteúdo |
|---|---|
| `src/Lume.Core` | Conversão, EPUB, edição, projetos e biblioteca, sem interface |
| `src/Lume.App` | Interface em Avalonia (MVVM) |
| `tests/Lume.Tests` | Testes (xUnit), só com PDFs sintéticos |
| `build` | Instalador e avisos de terceiros |

Pacotes: Avalonia, Avalonia.Controls.WebView, CommunityToolkit.Mvvm, PDFtoImage (MIT) e
PdfPig (Apache-2.0). Documentos: [Requisitos](docs/requisitos.md) · [Plano](docs/plano.md) ·
[Design](docs/design.md) · [Telas](docs/telas/)

## Privacidade

O Lume não usa a internet, a não ser quando você pede o envio ao Kindle.

## Licença

Grátis para usar, nos termos de [LICENCA.txt](LICENCA.txt); redistribuir, vender e modificar
exigem autorização. As bibliotecas de terceiros mantêm as próprias licenças (`build/licencas`).
Nunca envie PDFs, EPUBs ou capas de livros para este repositório.
