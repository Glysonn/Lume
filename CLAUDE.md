# Lume: memória do projeto para assistentes de IA

Leia também `docs/requisitos.md`, `docs/plano.md` e `docs/design.md`.

## O que é
App de desktop (macOS e Windows) que converte PDF em EPUB, com editor por blocos
e leitor. C# / .NET 10, Avalonia, offline.

## Como trabalhar com o dono do projeto
- Fale em português, em linguagem simples. É desenvolvedor C#, mas quer ver o app
  funcionando, sem precisar acompanhar o código.
- Antes de programar, mostre plano e telas e espere o "ok".
- Entregue em fases. Ao fim de cada uma, abra o app, diga o que testar e espere aprovação.
- Teste antes de mostrar e diga claramente o que não conseguiu testar.
- Commits pequenos, **sem** linha `Co-Authored-By` nem qualquer atribuição a IA.
- Em 31/12/2026 o dono pediu trabalho independente: seguir as fases até algo depender dele.

## Regras que não mudam
- Nunca versionar PDFs, EPUBs ou capas de livros. Testes usam PDFs sintéticos gerados pelo próprio código.
- Nunca apagar nem sobrescrever o PDF original.
- Nada de correção silenciosa em caso duvidoso: vira "Sugestão de revisão".
- Sem telemetria e sem rede. Busca online só no futuro, desligada por padrão. Única exceção, pedida pelo dono:
  o envio ao Kindle por e-mail, opcional, que só usa a rede quando a pessoa clica em Enviar.
- PDF e EPUB são arquivos não confiáveis: sanitizar HTML, leitor sem scripts e sem rede,
  ZIP protegido contra caminhos maliciosos.
- Não remover DRM nem quebrar senhas. PDF com senha abre só com a senha informada pelo usuário.
- Não usar .NET MAUI sem conversar.
- Edição em lote e outros formatos: preparar módulos, não implementar sem pedido. A biblioteca foi
  pedida e feita; coleções, etiquetas, importação em lote e escolha de pasta, não.

## Visual
Não pode parecer gerado por IA. Siga `docs/design.md` à risca.

## Situação (31/12/2026)
- Design e logo (opção A, "Marcador") aprovados.
- Fases 1 a 4 programadas e testadas no Windows. Falta o retorno do dono.
- Fase 5: só Windows, gerado localmente com `build/instalador-windows.ps1` (Inno Setup, sem GitHub Actions). O dono deixou o Mac para depois.
- Biblioteca feita (ver `docs/requisitos.md`), falta o retorno do dono. Nunca abrir o app sem
  `LUME_DADOS` em testes: migraria os dados reais dele e criaria a pasta em Documentos.
- Conversão ajustada com um PDF real do dono: defeito repetido no livro todo é corrigido e listado com "Desfazer"; o que é isolado vira sugestão.
- Nunca colocar texto dos livros do dono em testes ou comentários.
- Pendências que dependem do dono: testar com mais PDFs, testar no Mac, instalar Java para o `epubcheck`,
  enviar o protótipo `src/app.html` (nunca esteve no repositório).

## Comandos
- `dotnet test`
- `dotnet run --project src/Lume.App`
