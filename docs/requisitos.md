# Requisitos do Lume

## Tecnologia
- C# / .NET LTS, macOS e Windows. Avalonia 12 com MVVM (CommunityToolkit.Mvvm).
- Leitor: `NativeWebView` (`Avalonia.Controls.WebView`).
- PDF: avaliar PdfPig (texto, posições, fontes) e PDFtoImage/PDFium (miniaturas e capa).
- EPUB: `System.IO.Compression` e `System.Xml.Linq`.
- Tudo offline, sem telemetria.

## Fluxo
1. **Importar**: arrastar PDF, ou abrir EPUB ou projeto. Progresso e cancelar.
2. **Organizar**: editor por blocos.
3. **Estilo**: capa, título, autor, idioma, fonte, recuo, espaçamento, alinhamento, com prévia.
4. **Exportar**: "Salvar como" nativo (lembra a última pasta), validação em linguagem simples,
   "Abrir pasta" e "Enviar ao Kindle" (abre a página oficial e explica).

Tela inicial com a biblioteca. Salvamento automático. Textos em português do Brasil.
Tema claro e escuro.

## Biblioteca
- Estante com miniatura da capa (sem capa, uma capa lisa com o título), título, autor e quanto já
  foi lido; busca sem diferenciar acentos; ordem por lidos por último, título ou autor.
- Todo livro aberto entra (PDF quando a conversão termina; cancelar não adiciona).
- Uma pasta por livro em `Documentos\Biblioteca Lume\<id>` (`livro.json`, `original.pdf` ou
  `.epub`, projeto, capa), sem índice central. Com `LUME_DADOS`, dentro dessa pasta.
- Arquivo idêntico (SHA-256) não entra duas vezes; provável mesmo livro, o app pergunta.
- Ações: Abrir, Mostrar a cópia na pasta, Remover da biblioteca (para a Lixeira, nunca apagar de
  vez; o arquivo de fora não é tocado).
- "Salvar por cima" só para EPUB, no arquivo de onde veio, com cópia de segurança. Nunca gravar
  sobre o PDF, nem sobre a cópia dele.
- Recentes e projetos de antes entram sozinhos, só por cópia, com posições e marcadores.

## Editor por blocos
- Capítulos e páginas à esquerda, blocos no centro, leitor à direita.
- Tipos: título de capítulo, subtítulo, parágrafo, citação ou verso, imagem, nota de rodapé, separador.
- Editar, adicionar, apagar, duplicar, juntar, dividir, mudar tipo, arrastar, selecionar vários,
  desfazer e refazer.
- Criar, renomear, reordenar, juntar e excluir capítulos.
- Remover ou restaurar páginas do PDF, antes e depois da conversão, com miniaturas.
- Inserir páginas, texto e imagens. Trocar capa. Negrito e itálico.
- Localizar e substituir no livro todo. Ver a página original ao lado do bloco.

## Leitor
Imita um e-reader (tamanhos de Kindle, fonte ajustável, claro, sépia e escuro), sumário clicável,
atualização na hora. Abre EPUB sem DRM. Ao editar um EPUB existente, preservar o que o editor
não entende ou avisar antes de perder.

## Capa e metadados
- Trocar, recortar ou remover capa (imagem ou página do PDF).
- Título, autores, série e número, editora, data, idioma, ISBN, etiquetas, descrição.
- Funciona em EPUB existente sem alterar o texto; salva como cópia por padrão.
- Gravar no padrão EPUB.

## Problemas de conversão (cada um com teste e PDF sintético)
1. Falas que perderam o travessão e apareceram em itálico.
2. Palavras partidas ("En-tão", "nú- mero") sem quebrar "tornou-se" ou "arco-íris".
3. Parágrafos cortados no fim da linha ou da página.
4. Título de capítulo em duas linhas.
5. Cabeçalhos, rodapés, números de página e sumário antigo no meio do texto.
6. Marcas de marca-texto sobre a página.
7. Notas do tradutor no meio do parágrafo, que viram nota de rodapé.
8. Erros de digitação ou de OCR.

Casos duvidosos vão para "Sugestões de revisão" (aceitar ou rejeitar, um a um ou em grupo).
Nunca apagar nem sobrescrever o PDF original.

## Para o futuro (não implementar sem pedido)
Coleções, etiquetas, importação em lote, escolha da pasta da biblioteca, metadados em lote, outros
formatos, busca online de metadados e capas.

## Critérios de pronto
- Converter, editar, ler e salvar na pasta escolhida, no Mac e no Windows.
- EPUB passa no `epubcheck` sem erros.
- Teste compara o texto do PDF com o do EPUB e lista diferenças.
- Livro de 500 páginas não trava a interface.
- README explica como compilar, instalar e usar.
