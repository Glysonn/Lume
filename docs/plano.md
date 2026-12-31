# Plano das fases

**Fases 1 a 4 programadas e instalador do Windows pronto (31/12/2026). Instalador do Mac adiado.**

**Biblioteca (31/12/2026), pedida pelo dono:** a tela inicial virou a estante dos livros. Falta o
retorno dele. O que testar: se os livros de antes aparecem, converter um PDF, adicionar um EPUB,
buscar, ordenar e remover um livro (vai para a Lixeira).

Solução: `Lume.Core` (conversão, EPUB, metadados, sem interface), `Lume.App` (Avalonia)
e `Lume.Tests` (xUnit).

| Fase | Entrega | O que testar |
|---|---|---|
| 1 | Janela, importação, conversão e "Salvar como" | Converter um PDF e abrir o EPUB |
| 2 | Editor por blocos e capítulos | Editar, juntar, dividir, desfazer |
| 3 | Leitor integrado | Ler e ver a mudança na hora |
| 4 | Sugestões de revisão, estilos, abrir EPUB, capa e metadados | Aceitar sugestões, trocar capa |
| 5 | Instaladores `.dmg` e `.exe` pelo GitHub Actions | Instalar no Mac e no Windows |
| 6 | OCR offline (opcional, só se pedido) | PDF escaneado |

Antes da fase 1: conferir versões e licenças de Avalonia, `Avalonia.Controls.WebView`,
PdfPig e PDFtoImage.

Antes da fase 5: avisar sobre o custo de minutos do GitHub Actions
e sobre os alertas de segurança de app sem assinatura.
