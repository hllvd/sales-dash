## Checklist de Atrasados (`/#/late-checklist`): Acompanhamento de Contatos para Recuperar Contratos Late1–Late3

Lista de trabalho para consultores e gestores contatarem contratos em `Late1`, `Late2` ou `Late3` e tentarem retorná-los ao estado `Active`, substituindo o uso de planilhas baixadas. Protegida pela feature flag global `late_checklist` (desligada por padrão; SuperAdmin sempre tem acesso).

### Comportamento e Regras
- **Ciclo de atraso (item do checklist)**: cada vez que um contrato entra em Late1/Late2/Late3 vindo de outro estado, abre-se um novo item. Mudanças entre níveis Late mantêm o mesmo item (apenas atualizam o nível). Voltar a `Active` fecha o item como `Recuperado`; ir para `Defaulted` ou `Desistente` fecha como `Perdido`. Um contrato pode ter vários itens ao longo do tempo.
- **Atrasos e histórico**: cada contrato em `Late1`–`Late3` exibe o estado em português (`Atrasado 1`–`3`) com as mesmas cores de `/#/contracts`, os dias em atraso e, ao clicar no número do contrato ou cliente, abre o painel com o histórico completo de contatos e quantas vezes/meses o contrato atrasou no último ano.
- **Reset mensal da situação**: a coluna `Situação` considera apenas as tentativas do mês corrente (reiniciando a cada virada de mês), enquanto o histórico completo de tentativas permanece visível no painel do contrato.
- **Menu e abas**: acessível via `Ferramentas` → `Checklist de Atrasados` (selecionado automaticamente ao abrir `Ferramentas`). Para gestores (`admin`/`superadmin`), exibe duas abas (`Lista de Itens` e `Resumo`); no celular, a tabela exibe apenas Contrato, Cliente, Estado e Atraso, com ações e detalhes no modal ao clicar no contrato/cliente.
- **Histórico de status**: nova tabela `ContractStatusHistories` registra toda transição de status. A captura é centralizada em `AppDbContext.SaveChangesAsync`, cobrindo API, importações e demais fluxos. (Atualizações em massa via `ExecuteUpdate` não passam por esse hook.)
- **Tentativas de contato**: por item, múltiplas tentativas com resultado (`Contato efetuado` / `Não responde`), canal (`WhatsApp` / `Chamada` / `E-mail`), data/hora automática, usuário e observação opcional.
- **Funil / situação do item**: `Sem contato` (nenhuma tentativa) → `Não respondeu` (tentativas sem sucesso, precisa recontatar) → `Contato efetuado` (ao menos um contato efetuado).
- **Visibilidade**:
  - Consultor (`user`): contratos em que é o vendedor (`UserInternalId`) ou itens em que foi atribuído como responsável.
  - Gestor (`admin`): contratos dele e dos subordinados diretos (`ParentUserId`, primeiro nível) e itens atribuídos a eles.
  - SuperAdmin: todos os itens.
- **Atribuição de responsáveis (por item)**: gestor define vários responsáveis por item e pode adicionar/remover/editar a qualquer momento. Admin só atribui a si mesmo ou a subordinados diretos; SuperAdmin atribui a qualquer usuário ativo. Itens encerrados não aceitam novas atribuições nem contatos.
- **Estatísticas por consultor (Admin/SuperAdmin)**: no período (padrão: mês atual, itens cujo ciclo esteve aberto no período): atrasados, contatados (%), efetuados (% dos contatados), não responderam (% dos contatados), sem contato, recuperados (%) e linha de total. Cada item conta para o vendedor do contrato e para cada responsável atribuído.
- **Fora do escopo (por ora)**: exportação.
- **Dados do cliente e parcelas (planilha do Consultor)**: nova tabela `Customers` vinculada a `Contract.CustomerId`, populada exclusivamente nas importações do template `consultorDashboard`. Apenas `CustomerName` (`Consorciado`) é obrigatório; `CPF / CNPJ Cons.`, `e-mail` e `ddd` + `Telefone` são armazenados criptografados (`CustomerDataProtector` com AES-256-GCM via `SCRAPER_ENCRYPTION_KEY`/`CUSTOMER_ENCRYPTION_KEY` e fallback DataProtection), enquanto `Cidade`, `Estado` e os dados de parcela no contrato (`Quant.Parcelas Pagas`, `Data Proximo Vencimento`, `Valor da Parcela`, `Últ.Pagto Parcela`) ficam em texto/numérico normal. Campos descriptografados são exibidos no painel do contrato em `#/late-checklist`.

### Arquivos Modificados / Criados
- `SalesApp.Api/Models/LateChecklist.cs`, `Migrations/*_AddLateChecklist*`: entidades `ContractStatusHistory`, `LateChecklistItem`, `LateChecklistAssignment`, `LateChecklistContactAttempt`; migration com backfill dos contratos já atrasados e criação da flag `late_checklist`.
- `SalesApp.Api/Data/AppDbContext.cs`: mapeamentos e hook `TrackContractStatusChangesAsync`.
- `SalesApp.Api/Services/LateChecklistTransitions.cs`, `LateChecklistRules.cs`: regras puras (transições, dias, situação, escopo, estatísticas).
- `SalesApp.Api/Services/ILateChecklistService.cs`, `LateChecklistService.cs`, `Controllers/LateChecklistController.cs`, `DTOs/LateChecklistDtos.cs`: API `GET /api/late-checklist`, `POST /{id}/attempts`, `PUT /{id}/assignments`, `GET /assignable-users`, `GET /stats`.
- `client/sales-dash/src/components/LateChecklistPage.tsx`, `services/lateChecklistService.ts`, `App.tsx`, `components/Menu.tsx`, `constants/featureFlags.ts`: página, rota, menu e flag.
- `SalesApp.Tests/LateChecklistTests.cs`, `client/sales-dash/src/components/LateChecklistPage.test.tsx`: testes.

---

## Exportação de Contratos (`/#/contracts`): Paridade Completa de Filtros, Ordenação Determinística e AutoFilter no XLSX

Garante que a exportação em planilha `.xlsx` na tela `#/contracts` aplique rigorosamente todos os filtros ativos na listagem (incluindo Status do Contrato, Segmento e Cliente), retorne os mesmos contratos na mesma ordem determinística exibida na tabela e habilite AutoFilter nativo do Excel em cada aba gerada.

### Comportamento e Regras
- **Paridade Total de Filtros**:
  - `ContractExportRequest` e `POST /api/contracts/export` passam a aceitar e encaminhar `statuses`, `segments` e `customerName`, além dos filtros já existentes (`startDate`, `endDate`, `contractNumber`, `showUnassigned`, `matriculas`, `teamIds`, `userIds`, `awaitingPayment`).
  - `ContractsController.StartExport` propaga `isSuperAdmin` para `IExportService.StartExport` utilizando a mesma regra de `GetContracts`, permitindo que SuperAdmins exportem contratos com status `Desistente` quando selecionado no filtro.
  - No frontend (`ContractsPage.tsx`), o botão **Exportar XLSX** envia os valores atuais de todos os filtros (sem defasagem do debounce de 500ms) e bloqueia a exportação com mensagem de erro quando `Data Fim < Data Início`.
- **Ordem Determinística Idêntica à Listagem**:
  - `ContractRepository.ApplyOrphanPriority` adiciona `.ThenByDescending(c => c.Id)` como critério de desempate após a prioridade de contratos órfãos e `SaleStartDate` decrescente, garantindo que listagem (`GetPagedAsync`) e exportação (`GetAllAsync`) sigam exatamente a mesma sequência.
- **AutoFilter Nativo no XLSX**:
  - `ExportService.ProcessExportAsync` habilita `AutoFilter = true` no intervalo utilizado de cada aba (`Contratos 1`, `Contratos 2`, etc.).

### Arquivos Modificados / Criados
- `SalesApp.Api/DTOs/ContractExportRequest.cs`: Adição de `Statuses`, `Segments` e `CustomerName`.
- `SalesApp.Api/Controllers/ContractsController.cs`: Helper compartilhado `IsSuperAdminOrGlobalScope` e repasse de `isSuperAdmin` em `StartExport`.
- `SalesApp.Api/Services/IExportService.cs` e `SalesApp.Api/Services/ExportService.cs`: Repasse de `statuses`, `segments`, `customerName` e `isSuperAdmin` para `IContractRepository.GetAllAsync`, além de habilitação de `AutoFilter` nas abas do `.xlsx`.
- `SalesApp.Api/Repositories/ContractRepository.cs`: Critério de desempate determinístico `.ThenByDescending(c => c.Id)` em `ApplyOrphanPriority`.
- `client/sales-dash/src/services/apiService.ts`: Suporte a `statuses`, `segments` e `customerName` em `startContractExport`.
- `client/sales-dash/src/components/ContractsPage.tsx`: Envio de todos os filtros atuais na exportação e validação de intervalo de datas.
- `SalesApp.Tests/Services/ExportServiceTests.cs`, `SalesApp.IntegrationTests/Contracts/ContractExportIntegrationTests.cs` e `client/sales-dash/src/components/ContractsPage.test.tsx`: Testes unitários, de integração e de frontend cobrindo paridade de filtros, ordenação, `Desistente` e `AutoFilter`.
- `FEATURES.md`: Registro da documentação da funcionalidade.

---

## Importação de Contratos: Preservação de Atribuição de Contratos Existentes e Correção do Auto-Mapeamento de E-mail

Garante que contratos já existentes no sistema nunca tenham seu usuário atribuído (`UserInternalId`) sobrescrito automaticamente durante importações (Produção por Cota, Planilha do Consultor, Contratos, Importação por Lote e Scrape), evitando que o e-mail de um cliente que também é usuário do sistema ou o dono da matrícula reverta atribuições manuais anteriores.

### Comportamento e Regras
- **Preservação Estrita de Contratos Existentes**:
  - Em `BuildContractDashboardFromRowAsync` (`contractDashboard` / `consultorDashboard`) e `BuildContractFromRowAsync` (`Contracts`), contratos já existentes no banco (`existingContract != null`) não têm `UserInternalId` alterado pela importação — nem por `UserEmail` da planilha nem por fallback ao dono da matrícula.
  - Em contratos novos (`existingContract == null`), a atribuição continua normalmente via `UserEmail` ou dono da matrícula (respeitando `AutoAssignNewContractsToMatriculaOwner` no dashboard).
- **Exceção Explícita do Wizard de Importação**:
  - `ExecuteContractImportAsync` aceita o parâmetro opcional `allowOverwriteExistingUser` (padrão `false`). Apenas `WizardService.ImportWizardContractsAsync` passa `allowOverwriteExistingUser: true`, permitindo a reatribuição explícita no fluxo do Wizard.
- **Proteção na Reconciliação de `PendingContractClaims`**:
  - Tanto em `ImportExecutionService` quanto em `PendingClaimService`, solicitações pendentes só atribuem `UserInternalId` e `MatriculaId` quando o contrato ainda está sem usuário (`!contract.UserInternalId.HasValue`), nunca sobrescrevendo contratos já atribuídos.
- **Restrição do Auto-Mapeamento de `UserEmail`**:
  - Removidos os padrões genéricos `"email"`, `"e-mail"`, `"client email"` e `"customer email"` de `UserEmail` em `AutoMappingService` (mantendo apenas `"user email"`, `"useremail"` e `"user_email"`), evitando que a coluna de e-mail do cliente da planilha seja mapeada como dono do contrato.
  - Removido `{ "Email", "UserEmail" }` de `DefaultMappings` do template `contractDashboard` em `ImportsController`.
  - `AutoMappingService.SuggestMappings` agora filtra regras de padrão para só sugerir campos declarados em `templateFields` quando fornecidos (impedindo mapeamento de `UserEmail` em `consultorDashboard`).

### Arquivos Modificados / Criados
- `SalesApp.Api/Services/AutoMappingService.cs`: Restrição dos padrões de `UserEmail` e filtragem por `templateFields`.
- `SalesApp.Api/Controllers/ImportsController.cs`: Remoção de `{ "Email", "UserEmail" }` do `DefaultMappings` de `contractDashboard`.
- `SalesApp.Api/Services/IImportExecutionService.cs` e `SalesApp.Api/Services/ImportExecutionService.cs`: Parâmetro `allowOverwriteExistingUser = false`, preservação de `UserInternalId` em contratos existentes e proteção em `PendingContractClaims`.
- `SalesApp.Api/Services/WizardService.cs`: Envio explícito de `allowOverwriteExistingUser: true` no Wizard.
- `SalesApp.Api/Services/PendingClaimService.cs`: Proteção contra sobrescrita de contrato já atribuído.
- `SalesApp.Tests/AutoMappingServiceTests.cs` e `SalesApp.Tests/Services/ImportPreserveExistingAssignmentTests.cs`: Testes unitários cobrindo auto-mapeamento e preservação de atribuição.
- `FEATURES.md`: Registro da documentação da correção.

---

## Importação em Lote (`/#/batch-import`): Detecção de Arquivos Duplicados via Hash no DynamoDB com TTL de 30 Dias

Evita reprocessamentos acidentais e uploads duplicados na importação de contratos em lote (`/#/batch-import`), armazenando o hash SHA-256 dos arquivos concluídos na tabela `salesapp-data-cache` do DynamoDB com expiração automática (TTL de 30 dias), exibindo alerta detalhado na fila e solicitando confirmação explícita do usuário antes de iniciar o lote.

### Comportamento e Regras
- **Cálculo de Hash SHA-256 e Verificação Imediata**:
  - Ao arrastar ou selecionar arquivos na zona de upload, o frontend calcula o hash SHA-256 de cada arquivo no navegador através da Web Crypto API (`crypto.subtle.digest`) via `computeFileSha256`.
  - O frontend consulta o backend via `POST /api/imports/check-hashes` enviando a lista de hashes.
  - O backend (`DynamoDbFileHashCacheService`) consulta o DynamoDB por `PK = FILE_HASH#<sha256>`, `SK = METADATA` em poucos milissegundos.
- **Aviso Visual Não-Bloqueante na Fila de Arquivos**:
  - Arquivos já importados anteriormente recebem um alerta amarelo destacado diretamente na linha da tabela da fila:
    > *"Atenção: Arquivo idêntico já importado em DD/MM/AAAA às HH:mm por usuario@email.com (N linhas)."*
- **Modal de Confirmação Explícita ao Iniciar Importação**:
  - Se o usuário clicar em "Iniciar Importação" contendo arquivo(s) duplicado(s) na fila, um modal de confirmação lista os arquivos detectados e pergunta se o usuário deseja continuar e reimportá-los mesmo assim.
  - Ao clicar em "Cancelar", o modal fecha sem iniciar a importação; ao clicar em "Continuar e Reimportar", o lote é processado normalmente em série.
- **Persistência com TTL de 30 Dias apenas no Sucesso**:
  - O hash só é persistido no DynamoDB quando a importação for concluída com sucesso (`completed` ou `completed_with_errors`) no `confirmImport`. Se o upload falhar ou o usuário cancelar, o hash não é gravado.
  - Armazena metadados: `FileName`, `FileSize`, `UploadedByEmail`, `UploadedByName`, `UploadedAt`, `TotalRows`, `UploadId` e `TTL` (data atual + 30 dias em timestamp epoch).
  - Isolamento com fallback em memória para testes unitários, de integração e ambientes E2E (`_useMemoryOnly`).

### Arquivos Modificados / Criados
- `SalesApp.Api/Services/IFileHashCacheService.cs` e `SalesApp.Api/Services/DynamoDbFileHashCacheService.cs`: Serviço de cache de hash no DynamoDB (`salesapp-data-cache`) com TTL e fallback em memória.
- `SalesApp.Api/DTOs/FileHashDTOs.cs`: DTOs `CheckFileHashesRequest`, `FileHashCheckResultDto` e `FileHashMetadata`.
- `SalesApp.Api/Controllers/ImportsController.cs`: Endpoint `POST /api/imports/check-hashes`, injeção do serviço, cálculo de hash no upload e persistência no DynamoDB na conclusão do `confirmImport`.
- `SalesApp.Api/DTOs/ConfirmImportRequest.cs` e `ImportPreviewResponse.cs`: Adição do campo `FileHash`.
- `SalesApp.Api/Startup.cs`: Registro de `IFileHashCacheService` no container de injeção de dependência.
- `client/sales-dash/src/utils/hashUtils.ts`: Função pura `computeFileSha256` para cálculo de hash SHA-256 no cliente.
- `client/sales-dash/src/services/apiService.ts`: Métodos `checkFileHashes`, suporte a `fileHash` no `confirmImport` e `uploadImportFile`.
- `client/sales-dash/src/components/BatchImportPage.tsx`: Checagem assíncrona ao adicionar arquivos, alerta visual na fila, modal de confirmação e envio do hash no confirm.
- `SalesApp.Tests/Services/DynamoDbFileHashCacheServiceTests.cs`: Testes unitários do serviço backend (salvar, consultar, TTL de 30 dias, expiração, insensibilidade a maiúsculas).
- `SalesApp.IntegrationTests/Imports/ImportsControllerWorkflowTests.cs`: Teste de integração do ciclo completo (verificação inicial -> upload -> confirm com hash -> re-verificação como duplicado).
- `client/sales-dash/src/components/BatchImportPage.test.tsx`: Testes unitários do fluxo no frontend (formatação de data, alerta na fila, modal de confirmação, cancelamento e reimportação).
- `FEATURES.md`: Registro da documentação da funcionalidade.

---

## Extração Power BI (`pbi-scraper`): Suporte à Tela de Boas-Vindas ("Entrar") no Login do AVA PRO

Permite que os fluxos de extração e autenticação do robô (`pbi-scraper`) lidem com a nova tela de boas-vindas do AVA PRO (`https://avapro.ademicon.com.br/login`), onde um modal inicial ("Boas-vindas ao AVAPRO - Acesse com a sua matrícula de consultor") exige um clique no botão "Entrar" antes de exibir os campos de matrícula e senha.

### Comportamento e Regras
- **Detecção Não-Bloqueante do Estado da Página (`inspectInitialLoginState` / `ensureLoginFormReady`)**:
  - Após carregar a página (`page.goto(AVA_URL)`), o robô aguarda concorrentemente a presença do campo de matrícula (`input[type="text"]`) ou do botão com texto "Entrar".
  - Se a tela de boas-vindas for detectada, registra a etapa (`"Tela de boas-vindas ('Boas-vindas ao AVAPRO') detectada. Clicando em 'Entrar'..."`), clica no botão e aguarda a renderização do campo `input[type="text"]`.
  - Se a página carregar diretamente os inputs de credenciais (fluxo anterior ou sem modal), prossegue imediatamente sem bloqueios desnecessários.
- **Reaproveitamento Consistente**:
  - Implementado como função pura auxiliar (`inspectInitialLoginState`) e orquestrador reutilizável (`ensureLoginFormReady`) em `pbi-scraper/auth.js`.
  - Integrado de forma homogênea em `pbi-scraper/auth.js` (`getTokenFromLogin` e `verifyCredentialsOnly`), `pbi-scraper/captureTemplate.js` e `pbi-scraper/scrapeConsultor.js`.
- **Testes Unitários**:
  - Testes em `pbi-scraper/test-auth-errors.js` cobrindo o helper puro `inspectInitialLoginState` e mock de transição de página no `ensureLoginFormReady`.

---

## Importação em Lote (`/#/batch-import`): Importação Serial de Múltiplos Arquivos para Superadmin

Permite que usuários com perfil `superadmin` façam o upload e a importação de múltiplos arquivos de contratos (planilhas CSV, XLSX e XLS do Dashboard de Contratos ou do Relatório do Consultor) simultaneamente através de drag-and-drop ou seleção múltipla, processando cada arquivo em série com detecção automática de cabeçalho, acompanhamento em tempo real por barra de progresso e sumário detalhado por arquivo.

### Comportamento e Regras
- **Acesso Restrito a Superadmin**:
  - Exibido no menu lateral sob a seção "Importação" (`Menu.tsx`) exclusivamente para usuários com role `superadmin` ou permissão `system:superadmin`.
  - Proteção na própria página (`BatchImportPage.tsx`), exibindo alerta de acesso restrito caso um usuário não autorizado tente navegar diretamente para `#/batch-import`.
- **Área de Drag-and-Drop e Seleção Múltipla**:
  - Zona de upload suportando múltiplos arquivos simultaneamente via arrastar-e-soltar ou clique com seletor de arquivos.
  - Formatos suportados: `.csv`, `.xlsx`, `.xls`.
  - Exibição de fila de arquivos selecionados com nome, tamanho formatado (B, KB, MB) e status individual (`idle`, `uploading`, `mapping`, `confirming`, `success`, `warning`, `error`).
  - Possibilidade de remover arquivos individuais da fila ou limpar todos antes de iniciar a importação.
- **Configurações e Opções Padrão**:
  - Exibe as 6 opções de importação compatíveis com o modal de contratos, com os mesmos valores padrão:
    - Pular linhas sem número de contrato (`skipMissingContractNumber`: `true`)
    - Criar grupos automaticamente se não existirem (`allowAutoCreateGroups`: `true`)
    - Criar pontos de venda automaticamente se não existirem (`allowAutoCreatePVs`: `true`)
    - Atualizar matrícula em contratos existentes (`updateMatriculaOnExisting`: `false`)
    - Atualizar valor total em contratos existentes (`updateTotalAmountOnExisting`: `true`)
    - Atualizar data de início em contratos existentes (`updateStartDateOnExisting`: `true`)
- **Processamento Serial e Resiliência a Falhas**:
  - Arquivos são processados rigorosamente um a um (em série), prevenindo concorrência e locks no banco de dados SQLite (`database is locked`).
  - Para cada arquivo:
    1. Upload para o endpoint correspondente (`/imports/upload` ou `/imports/dashboard/upload`).
    2. Detecção automática de cabeçalho e validação de campos obrigatórios.
    3. Mapeamento e confirmação (`confirmImport`) com as opções configuradas.
  - Se um arquivo falhar ou tiver erros de validação, o sistema registra o erro, marca o status do arquivo e prossegue com o processamento dos arquivos restantes na fila.
  - **Otimização de Paginação por Chave (Keyset Pagination)**:
    - O backend (`ImportsController.cs`) processa linhas em lotes de 2.500 usando `r.Id > lastProcessedId` em vez de `OFFSET` com `Skip()`, reduzindo o tempo de processamento de arquivos massivos (como planilhas de 100k linhas) de ~10 minutos para ~2-3 minutos e eliminando o consumo exponencial de CPU em SQLite.
  - **Resiliência a Timeout HTTP (504 Gateway Timeout)**:
    - O frontend (`apiService.ts`) detecta desconexões de rede ou erro `504` do Nginx durante `confirmImport` e automaticamente passa a consultar periodicamente (`getImportStatus`) o status do upload a cada 5 segundos até a conclusão (`completed` ou `completed_with_errors`). O progresso de linhas processadas é informado em tempo real na interface através do callback `onProgress`.
    - Ajuste nos timeouts de proxy do Nginx (`proxy_read_timeout 1200s`, `proxy_send_timeout 1200s`) e limite de payload (`client_max_body_size 100M`) em `nginx.conf`, `nginx.local.conf` e `nginx.e2e.conf`.
- **Barra de Progresso e Sumário Final**:
  - Barra de progresso visual em tempo real mostrando a porcentagem e a quantidade de arquivos processados.
  - Ao término do lote, exibe cartões com métricas consolidadas (arquivos com sucesso, arquivos com erro, linhas processadas, linhas rejeitadas).
  - Acordeão expansível por arquivo contendo:
    - Badge de status e contadores de linhas processadas e rejeitadas.
    - Listagem de grupos criados e PVs criados automaticamente.
    - Alerta de contratos desistentes identificados.
    - Avisos e mensagens de erro detalhadas.
    - Botão de download do CSV de linhas rejeitadas (`downloadFailedRowsCsv`) quando houver linhas com falha.

### Arquivos Modificados / Criados
- `client/sales-dash/src/components/BatchImportPage.tsx`: Componente completo da página de importação em lote.
- `client/sales-dash/src/components/Menu.tsx`: Adição do item "Importação em Lote" com restrição a superadmin e sincronização do hash `#/batch-import`.
- `client/sales-dash/src/App.tsx`: Registro da rota `#/batch-import` apontando para `BatchImportPage`.
- `client/sales-dash/src/services/apiService.ts`: Ajuste no roteamento de `configureImportMappings` e `confirmImport` para suportar o prefixo `imports/dashboard` de consultor.
- `client/sales-dash/src/components/BatchImportPage.test.tsx`: Testes unitários do fluxo de upload, opções, processamento serial e exibição do sumário.
- `client/e2e-test/e2e/batch_import.spec.ts`: Teste E2E cobrindo upload em lote, barra de progresso e sumário de resultados.
- `FEATURES.md`: Registro da documentação da funcionalidade.

---

## Importação de Contratos (`/#/contracts`): Remoção da Seleção Manual de Template e Detecção Automática via Backend

Remove a seleção manual de modelo de importação no modal de upload (`BulkImportModal`), delegando integralmente ao backend a identificação automática do template apropriado com base no cabeçalho do arquivo enviado.

### Comportamento e Regras
- **Remoção da Seleção Manual na Interface (`BulkImportModal.tsx`)**:
  - Eliminado o dropdown `#templateSelection` (*"Selecione o Modelo de Importação"*). Usuários de qualquer perfil (incluindo `superadmin`) não precisam mais escolher manualmente entre `contractDashboard`, `consultorDashboard` ou outros templates ao importar contratos.
- **Detecção Automática e Transparente no Backend (`ImportsController.cs`)**:
  - Ao realizar o upload na rota de contratos, o backend examina os cabeçalhos das colunas do arquivo. Se identificar colunas características do relatório de consultor (`Nº Contrato`, `n_contrato`, `Sum(2 Rel Carteira.n_contrato)`, `Cod.Comissionado`, `Definição.Situação`, `Identificador.Cota`, etc.), seleciona automaticamente o modelo `consultorDashboard` (ID 4); caso contrário, utiliza o modelo `contractDashboard` (ID 3).
  - O retorno da API (`ImportPreviewResponse`) fornece `templateId` e `templateName` correspondentes ao modelo detectado.
- **Sincronização de Estado e Opções no Frontend**:
  - No sucesso do upload (ou ao avançar após alerta de divergência), o modal atualiza seu estado `selectedTemplate` com `resp.data.templateId`.
  - O painel de opções de importação (`allowAutoCreateGroups`, `allowAutoCreatePVs`, `skipMissingContractNumber`, `updateMatriculaOnExisting`, `updateTotalAmountOnExisting`, `updateStartDateOnExisting`) passa a contemplar tanto o template `contractDashboard` (3) quanto `consultorDashboard` (4).
- **Testes & Qualidade**:
  - Testes unitários atualizados em `BulkImportModal.test.tsx` cobrindo a ausência do seletor e a atualização de opções baseada no retorno da detecção.
  - Testes E2E adaptados em `import_consultor_dashboard.spec.ts`, `import_wizard_aliases.spec.ts` e `import_error_csv_download.spec.ts`.

### Arquivos Modificados
- `client/sales-dash/src/components/BulkImportModal.tsx`: Remoção do seletor de template, sincronização de `selectedTemplate` com a resposta do upload e ampliação da exibição de opções para template 4.
- `client/sales-dash/src/components/BulkImportModal.test.tsx`: Testes unitários do modal sem o dropdown e validando detecção automática de `consultorDashboard`.
- `client/e2e-test/e2e/import_wizard_aliases.spec.ts` e `client/e2e-test/e2e/import_error_csv_download.spec.ts`: Remoção/adaptação da interação com o seletor `#templateSelection`.
- `FEATURES.md`: Registro da funcionalidade.

---

## Extração Power BI (`/#/scrapes/runs/{runId}`): Download do CSV no S3 para Superadmin

Permite que usuários `superadmin` baixem os arquivos CSV gerados por execuções de scrape diretamente do Amazon S3 a partir da tela de detalhes da execução (`/#/scrapes/runs/{runId}`).

### Comportamento e Regras
- **Acesso Restrito**: Disponível exclusivamente para `superadmin` (validado via `[Authorize(Roles = "superadmin")]` e `IsSuperAdmin()` no backend e exibido apenas para `superadmin` no frontend).
- **Persistência e Leitura da Chave S3**: `ScrapeLogEntry`, `MapToEntry` e `DeduplicateJobs` em `ScrapeDynamoLogService.cs` passam a ler e mesclar `S3Bucket` e `S3Key` gravados no DynamoDB para novos jobs concluídos.
- **URL Pré-Assinada Sob Demanda**: O endpoint `GET /api/scrape/runs/{runId}/download` valida a existência do objeto no S3 (`GetObjectMetadataAsync`) e gera uma nova URL pré-assinada (`GET`, validade de 5 minutos, `Content-Disposition: attachment`) a cada clique — sem armazenar a URL em cache, garantindo que cliques posteriores após expiração continuem funcionando.
- **Auditoria**: Cada geração de URL registra em log de aplicação (`ILogger.LogInformation`) o e-mail do superadmin, `runId`, `jobId`, `bucket`, `key` e data de expiração.
- **Interface**: O botão **"Baixar CSV"** aparece ao lado de **"Atualizar"** quando existe ao menos um job com status `Succeeded` e `s3Key` preenchida, disparando o download automático no navegador.

### Arquivos Modificados
- `SalesApp.Api/Services/ScrapeDynamoLogService.cs`: Propriedades `S3Bucket`/`S3Key` em `ScrapeLogEntry`, leitura em `MapToEntry` e mesclagem em `DeduplicateJobs`.
- `SalesApp.Api/Controllers/ScrapeController.cs`: Endpoint `GET /api/scrape/runs/{runId}/download`, DTO `ScrapeDownloadLinkDto` e helpers puros `SelectDownloadableJobs` / `BuildDownloadFileName`.
- `client/sales-dash/src/services/scrapeService.ts`: Campos `s3Bucket`/`s3Key` em `ScrapeJob`, interface `ScrapeDownloadLink` e método `getRunDownloadLinks`.
- `client/sales-dash/src/components/Scrape/ScrapeRunDetailPage.tsx`: Helper `hasDownloadableCsv`, handler `handleDownloadCsv` e botão **"Baixar CSV"**.
- `SalesApp.Tests/Services/ScrapeCancellationTests.cs` e `client/sales-dash/src/components/Scrape/ScrapeRunDetailPage.test.ts`: Testes unitários backend e frontend.

---

## Contratos (`/#/contracts`): Remoção do Filtro e Coluna "Aguardando Pagamento"

Remove o filtro dedicado **Aguardando Pagamento** e a coluna opcional **Aguardando Pagamento** da listagem principal de contratos (`/#/contracts`), mantendo o fluxo de retenção e o filtro de status funcionando normalmente.

### Comportamento e Regras
- **Remoção na Interface (`ContractsPage.tsx`)**:
  - Removido o seletor `Aguardando Pagamento` da barra de filtros e o parâmetro `awaitingPayment` das chamadas de listagem e exportação na tela `/#/contracts`.
  - Removida a coluna `Aguardando Pagamento` da tabela e seu checkbox de visibilidade no modal de **Configurações > Colunas**.
- **Retrocompatibilidade com `localStorage`**:
  - Ao carregar `contracts_visibleColumns` do `localStorage`, apenas as chaves válidas atuais de `DEFAULT_COLUMNS` são preservadas, descartando com segurança a chave legada `awaitingPayment` para usuários que haviam habilitado a coluna anteriormente.
- **Funcionalidades Preservadas**:
  - O switch de **Retenção** (*"Mostrar contratos como não pago, como 'Aguardando pagamento'"*) no modal de Configurações e a opção `AwaitingPayment` no filtro **Status do Contrato** permanecem inalterados, assim como o suporte no backend e em `/#/monitoring/contracts`.

### Arquivos Modificados
- `client/sales-dash/src/components/ContractsPage.tsx`: Remoção do filtro, da coluna, do checkbox de configuração e sanitização de `contracts_visibleColumns`.
- `client/sales-dash/src/components/ContractsPage.test.tsx`: Teste unitário validando a ausência do filtro/coluna e a retrocompatibilidade com `localStorage` contendo `awaitingPayment: true`.
- `FEATURES.md`: Registro da alteração.

---

## Contratos (`/#/contracts`): Filtros por Segmento e Nome do Cliente

Adiciona dois novos filtros à listagem principal de contratos (`/#/contracts`): filtro por **Segmento** (seleção múltipla vinculada ao segmento do grupo do contrato) e filtro por **Cliente** (busca parcial por nome do cliente com delay/debounce ao digitar).

### Comportamento e Regras
- **Filtro por Segmento (`MultiSelect`)**:
  - Permite selecionar múltiplos segmentos (`Lar` = 1, `Motores` = 2, `Serviços` = 3).
  - Por padrão, exibe o placeholder `"Todos"` (nenhum item selecionado), retornando contratos de todos os segmentos.
  - Quando um ou mais segmentos são selecionados, o backend filtra os contratos através do grupo vinculado (`c.Group != null && c.Group.Segment != null && segments.Contains(c.Group.Segment.Value)`).
- **Filtro por Nome do Cliente (`input` com debounce)**:
  - Campo de texto com delay (debounce de `500ms`) que dispara automaticamente a consulta ao digitar.
  - O backend realiza busca parcial case-insensitive (`Contains` / `include`) sobre `Contract.CustomerName`.
- **Paginação, Agregação e Limpeza de Filtros**:
  - A alteração de qualquer um dos dois novos filtros reseta a paginação para a página 1 e recalcula o resumo de agregação (`GetAggregationAsync`).
  - O botão **"Limpar Filtros"** é exibido quando há segmentos selecionados ou texto no filtro de cliente, e limpa ambos os estados ao ser acionado.

### Arquivos Modificados
- `SalesApp.Api/Repositories/IContractRepository.cs` e `SalesApp.Api/Repositories/ContractRepository.cs`: Suporte aos parâmetros `segments` e `customerName` em `BuildFilteredQuery`, `GetAllAsync`, `GetPagedAsync` e `GetAggregationAsync`.
- `SalesApp.Api/Controllers/ContractsController.cs`: Recebimento de `segments` e `customerName` via query string em `GET /api/contracts`.
- `client/sales-dash/src/services/contractService.ts`: Inclusão de `segments` e `customerName` na montagem dos parâmetros de `getContracts`.
- `client/sales-dash/src/components/ContractsPage.tsx`: Componentes de filtro de Segmento (`MultiSelect`) e Cliente (`input`), estados com debounce de `500ms` e integração com "Limpar Filtros".
- `SalesApp.Tests/ContractRepositoryTests.cs`, `SalesApp.Tests/ContractsControllerTests.cs`, `client/sales-dash/src/services/contractService.test.ts` e `client/sales-dash/src/components/ContractsPage.test.tsx`: Testes unitários cobrindo os novos filtros no backend e no frontend.

---

## Importação da Planilha do Consultor (Versão Exportada do PowerBI) com Auto-detecção Transparente

Permite a importação direta de arquivos no formato exportado do Relatório do Consultor do PowerBI (com cabeçalhos legíveis como `Nº Contrato`, `R$ Bem Venda`, `Data.Venda`, `Grupo`, `Cota`, `Consorciado`, `Cod.Comissionado`, `Últ.Pagto Parcela`, `Quant.Parcelas Pagas`, etc.) através do fluxo padrão de importação de contratos na aplicação ("Produção por Cota"), com identificação automática do template pelo backend.

### Comportamento e Regras
- **Auto-detecção Transparente no Backend ([ImportsController.cs](file:///Users/hudson/development/sales-dash/SalesApp.Api/Controllers/ImportsController.cs))**:
  - Ao realizar o upload no endpoint `/api/imports/dashboard/upload` (ou com `templateId = 3`), a API inspeciona o cabeçalho das colunas do arquivo.
  - Se identificar as colunas correspondentes ao Consultor (`Nº Contrato`, `n_contrato`, `Cod.Comissionado`, `Definição.Situação`, `2 Rel Carteira.` ou `Identificador.Cota`), o sistema chaveia automaticamente para o template `consultorDashboard` (ID 4).
  - O particionamento da coluna `Cota` por ponto e vírgula (utilizado apenas no layout anterior do dashboard) é ignorado, utilizando as colunas diretas da planilha do consultor.
  - O template `consultorDashboard` está habilitado tanto para administradores (`admin`) quanto para superadministradores (`superadmin`).
- **Mapeamento Padrão dos Campos ([ImportsController.cs](file:///Users/hudson/development/sales-dash/SalesApp.Api/Controllers/ImportsController.cs))**:
  - Campos obrigatórios (7): `ContractNumber` (`Nº Contrato`), `TotalAmount` (`R$ Bem Venda`), `SaleStartDate` (`Data.Venda`), `GroupId` (`Grupo`), `Quota` (`Cota`), `CustomerName` (`Consorciado`), `MatriculaNumber` (`Cod.Comissionado`).
  - Campos opcionais mapeados automaticamente: `Status` (`Definição.Situação`), `PvId` (`Cod.Ponto de Venda`), `PvName` (`Ponto de Venda`), `Version` (`Versão`), `Category` (`Bem`), `CustomerDocument` (`CPF / CNPJ Cons.`), `LastPaymentDate` (`Últ.Pagto Parcela`), `OverdueInstallments` (`Quant.Parcelas em Atraso`), `PaidInstallments` (`Quant.Parcelas Pagas`), `CancellationDate` (`Data.Cancelamento.Cota`), `FirstAssemblyDate` (`Data Primeira Assembleia`).
- **Regras de Negócio e Derivação de Status ([ImportExecutionService.cs](file:///Users/hudson/development/sales-dash/SalesApp.Api/Services/ImportExecutionService.cs) e [ConsultorStatusEvaluator.cs](file:///Users/hudson/development/sales-dash/SalesApp.Api/Services/ConsultorStatusEvaluator.cs))**:
  - **Pagamento (`HasPayment`)**: Se a coluna `Tem Pagamento?` não estiver presente no arquivo, o sistema avalia `Quant.Parcelas Pagas > 0` (`hasPayment = true` se > 0, `false` se = 0), com fallback para a presença de data válida em `Últ.Pagto Parcela`.
  - **Desistência**: Contratos com situação `Excluido` / `Cancelado` são classificados como `Desistente` se `Quant.Parcelas Pagas == 0` OU se `Data.Cancelamento.Cota < Data Primeira Assembleia`. Caso contrário, são classificados como `Defaulted`.
  - **Descarte de Linhas sem Contrato**: Linhas sem número de contrato são descartadas de forma segura quando a opção `SkipMissingContractNumber` estiver ativa (padrão).

### Arquivos Modificados
- `SalesApp.Api/Controllers/ImportsController.cs`: Registro do template `consultorDashboard` (ID 4), permissões para `admin` e auto-detecção transparente no upload de arquivos.
- `SalesApp.Api/Services/ImportExecutionService.cs`: Avaliação de `HasPayment` priorizando `Quant.Parcelas Pagas > 0` antes do fallback de data de último pagamento.
- `SalesApp.Api/Services/ConsultorStatusEvaluator.cs`: Detecção ampliada de linhas do consultor suportando `Identificador.Cota`, `Nº Contrato` e `Cod.Comissionado`.
- `SalesApp.IntegrationTests/Imports/ImportsControllerTemplateTests.cs`: Atualização dos testes de listagem de templates para incluir `consultorDashboard`.
- `SalesApp.IntegrationTests/Imports/ConsultorImportWorkflowTests.cs`: Testes de integração validando auto-detecção no upload, cálculo de `HasPayment`, classificação de `Desistente` e descarte de linhas sem contrato.
- `client/e2e-test/e2e/import_consultor_dashboard.spec.ts`: Teste E2E Playwright de ponta a ponta validando upload do arquivo legível do consultor, auto-detecção do template no frontend/backend, confirmação da importação e verificação dos contratos refletidos na tabela com filtros de status.
- `client/e2e-test/playwright.config.ts`: Registro do teste `import_consultor_dashboard.spec.ts` no projeto `tear-2b-roles`.

---

## Controle de Acesso Granular à Extração PowerBI para Admins Selecionados (`CanAccessPowerBiScrape`) e Gestão de Propriedade de Conectores

Permite que `superadmins` habilitem o acesso ao módulo de Extração PowerBI (`#/scrapes`) individualmente para administradores específicos (`Role == "admin"`), mantendo cada `admin` autorizado restrito aos seus próprios conectores e logs, enquanto `superadmins` criam conectores, atribuem/alteram o responsável de cada conector e visualizam todos os logs do sistema.

### Comportamento e Regras
- **Habilitação por Usuário ([User.cs](SalesApp.Api/Models/User.cs), [UsersController.cs](SalesApp.Api/Controllers/UsersController.cs), [JwtService.cs](SalesApp.Api/Services/JwtService.cs), [UserForm.tsx](client/sales-dash/src/components/UserForm.tsx))**:
  - Coluna booleana `CanAccessPowerBiScrape` (padrão `false`) na tabela `Users` (migration `20261124100000_AddCanAccessPowerBiScrapeToUser`).
  - No modal de **Criar / Editar Usuário** (`#/users`), usuários `superadmin` visualizam o checkbox **"Liberar acesso à Extração PowerBI"** quando a função selecionada é `Administrador`.
  - O token JWT inclui a claim `perm = "scrapes:access"` para `superadmin` e para `admin` com `CanAccessPowerBiScrape == true`. O item de menu **"Extração Power Bi"** ([Menu.tsx](client/sales-dash/src/components/Menu.tsx)) só é exibido para esses usuários.
- **Regras de Conectores e Propriedade ([ScrapeController.cs](SalesApp.Api/Controllers/ScrapeController.cs), [ScrapeDashboard.tsx](client/sales-dash/src/components/Scrape/ScrapeDashboard.tsx))**:
  - **Criação ("Nova Conta") e Exclusão ("Remover")**: exclusivas de `superadmin`.
  - **Edição, Teste e Extração**: `admin` com `CanAccessPowerBiScrape == true` visualiza e edita apenas os seus próprios conectores remotos (`OutputMode == "sqs"`). `admin` sem a flag recebe `403 Forbid`.
  - **Seletor de Responsável pelo Conector**: dentro de **"Opções Avançadas"** no modal do conector (exclusivo para `superadmin`), o seletor **"Responsável pelo Conector (Admin)"** lista os administradores ativos com permissão PowerBI habilitada (`GET /api/scrape/eligible-owners`) e permite definir/transferir de quem é o conector. Na tabela de **"Vínculos de Contas"**, o `superadmin` visualiza a coluna **"Responsável (Dono)"**.
- **Logs de Execução Sempre Vinculados ao Dono do Conector ([ScrapeOrchestrator.cs](SalesApp.Api/Services/ScrapeOrchestrator.cs) e [ScrapeController.cs](SalesApp.Api/Controllers/ScrapeController.cs))**:
  - Toda extração (seja disparada pelo próprio `admin`, pelo `superadmin` ou pelo agendador automático) grava o log no DynamoDB em nome do **dono do conector** (`config.User.Id` e `config.User.Email`).
  - Em **Histórico de Extrações** (`GET /api/scrape/runs/me`), o `admin` autorizado vê apenas os logs dos seus conectores, enquanto o `superadmin` visualiza todos os logs de todos os usuários.

---

## Importação PowerBI Consultor: Regra Ampliada para Status "Desistente"

Aprimora a regra de derivação de status no momento da importação de relatórios do Consultor (PowerBI / Scraper) para classificar contratos como `Desistente` com base na data de cancelamento versus a primeira assembleia.

### Comportamento e Regras
- **Derivação de Status para Contratos com Situação Excluído/Cancelado**:
  - Quando a situação no relatório consultor for `EXCLUIDO`, `Excluido`, `Cancelado` ou `Defaulted`, o status canônico `Desistente` é atribuído se **pelo menos uma** das seguintes condições for verdadeira (OU lógico):
    1. **Parcelas pagas zeradas**: `Quant.Parcelas Pagas == 0`.
    2. **Cancelamento antes da 1ª assembleia**: A data de desistência/cancelamento (`2 Rel Carteira.Data.Cancelamento.Cota`) for estritamente anterior à data da primeira assembleia (`2 Rel Carteira.Data Primeira Assembleia`).
  - Caso contrário (se houver parcelas pagas > 0 e a data de cancelamento for na data ou após a 1ª assembleia, ou datas ausentes), o contrato é classificado como `Defaulted`.
- **Mapeamentos de Colunas**:
  - `2 Rel Carteira.Data.Cancelamento.Cota` e `Data.Cancelamento.Cota` mapeados para `CancellationDate`.
  - `2 Rel Carteira.Data Primeira Assembleia` e `Data Primeira Assembleia` mapeados para `FirstAssemblyDate`.
  - Suporte resiliente a datas nos formatos ISO, US, Brasileiro, serial Excel (OADate) e Unix timestamp via `TryParseFlexibleDate`.
- **Alinhamento do Scraper**:
  - O script de validação `pbi-scraper/scripts/validate-consultor.js` foi atualizado com a mesma regra em `deriveConsultorStatus` e `deriveScrappedStatus`.

### Arquivos Modificados
- `SalesApp.Api/Services/ConsultorStatusEvaluator.cs`: Adicionados parâmetros `cancellationDate` e `firstAssemblyDate` ao método `DeriveStatus` com avaliação do OU lógico.
- `SalesApp.Api/Services/ImportExecutionService.cs`: Extração de `cancellationDate` e `firstAssemblyDate` das linhas do consultor e repasse ao `ConsultorStatusEvaluator`.
- `SalesApp.Api/appsettings.json` e `SalesApp.IntegrationTests/appsettings.json`: Mapeamentos de `CancellationDate` e `FirstAssemblyDate`.
- `pbi-scraper/scripts/validate-consultor.js`: Espelho fiel da derivação de status e extração de colunas.
- `SalesApp.IntegrationTests/Imports/ConsultorStatusEvaluatorTests.cs`: Testes cobrindo todas as combinações de cancelamento antes/depois da assembleia e parcelas pagas.

---

## Plano de Carreira: Exclusão de Contratos Deletados (`IsActive == false`)

Garante que contratos excluídos (soft-deleted, com `IsActive = false`) não sejam contabilizados em nenhuma etapa ou métrica do Plano de Carreira (`#/career-plan`).

### Comportamento e Regras
- **Avaliação de Nível e Metas (`EvaluateUserCareerPlanAsync`)**:
  - A consulta de contratos do usuário filtra explicitamente `c.UserInternalId == user.InternalId && c.IsActive`.
  - Contratos deletados não entram no cálculo de produção (12m, 15m), produção ativa, produção comercializada ou retenção.
- **Simulação de Plano de Carreira (`SimulateUserCareerPlanAsync`)**:
  - Apenas contratos ativos são carregados para receber eventuais overrides de simulação.
- **Tabela de Acompanhamento RT (`GetUserContractRtDetailsAsync`)**:
  - Contratos deletados não aparecem na listagem ou paginação da tabela de RT.
- **Defesa em Profundidade**:
  - `ContractEligibility.IsEligible`: retorna imediatamente `false` se `contract.IsActive` for falso.
  - `ContractPaymentTracking.IsEligibleContract`: retorna imediatamente `false` se `contract.IsActive` for falso.
  - `CareerMetricsCalculator`: filtros explícitos `c.IsActive` ao calcular produção comercializada, produção ativa e retenção.

### Arquivos Modificados
- `SalesApp.Api/Services/CareerPlanService.cs`: Filtro `c.IsActive` nas queries de avaliação, simulação e RT.
- `SalesApp.Api/CareerPlan/ContractEligibility.cs`: Verificação `!contract.IsActive`.
- `SalesApp.Api/CareerPlan/ContractPaymentTracking.cs`: Verificação `!contract.IsActive`.
- `SalesApp.Api/CareerPlan/CareerMetricsCalculator.cs`: Filtros de `c.IsActive` nos cálculos agregados.
- `SalesApp.Tests/CareerPlan/ContractEligibilityTests.cs`: Teste unitário para contrato inativo.
- `SalesApp.Tests/CareerPlan/ContractPaymentTrackingTests.cs`: Teste unitário para contrato inativo.
- `SalesApp.IntegrationTests/CareerPlan/CareerPlanControllerTests.cs`: Teste de integração de ponta a ponta validando que contratos deletados são excluídos da avaliação e da tabela RT.

---

## Monitoramento: Contratos por Atualização e Cobertura de Scrape

Adiciona a tela de monitoramento de recência de atualização de contratos (`#/monitoring/contracts`), acessível exclusivamente por Superadministradores através do menu **Monitoramento > Contratos**. O objetivo é permitir auditar e verificar se o processo de scrape está cobrindo e atualizando adequadamente todos os contratos da base.

### Comportamento e Regras
- **Filtros por Faixas de Desatualização (`>` / Stale)**:
  - `> 1 hora` (`moreThan1Hour`): Contratos desatualizados há mais de 1 hora (`UpdatedAt < now - 1h`).
  - `> 3 horas` (`moreThan3Hours`): Contratos desatualizados há mais de 3 horas (`UpdatedAt < now - 3h`).
  - `> 6 horas` (`moreThan6Hours`): Contratos desatualizados há mais de 6 horas (`UpdatedAt < now - 6h`).
  - `> 1 dia` (`moreThan1Day`): Contratos desatualizados há mais de 24 horas (`UpdatedAt < now - 24h`).
  - `> 3 dias` (`moreThan3Days`): Contratos desatualizados há mais de 3 dias (`UpdatedAt < now - 3d`).
  - `> 1 semana` (`moreThan1Week`): Contratos desatualizados há mais de 7 dias (`UpdatedAt < now - 7d`).
  - `> 1 mês` (`moreThan1Month`): Contratos desatualizados há mais de 1 mês (`UpdatedAt < now - 1 mês`).
  - `Todos` (`total`): Base total de contratos ativos no sistema.
- **Cards de Resumo no Topo (Acesso Rápido)**:
  - Cards interativos no topo da página exibindo a contagem de contratos em cada faixa de recência.
  - Clicar em qualquer card filtra instantaneamente a listagem na tabela, aplicando realce visual ativo (borda e fundo sutil).
- **Filtros Específicos**:
  - Seletor de Última Atualização sincronizado com os cards no topo.
  - Filtro por Data Início e Data Fim (comparando com a data de venda do contrato `SaleStartDate`; inicializado por padrão com "15 meses" atrás na Data Início e data atual na Data Fim, idêntico à tela `/#/contracts`, com persistência em `localStorage`).
  - Filtro por Equipe (`MultiSelect`).
  - Filtro por Matrícula (`MultiSelect` com busca e adição via Enter).
  - Filtro por Usuário (`MultiSelect`).
  - Botão de "Limpar Filtros" exibido condicionalmente quando há filtros aplicados.
- **Tabela de Dados em Modo Auditoria**:
  - Mantém o padrão visual, colunas e ordenação da página principal de "Contratos": Número do Contrato, Usuário, Equipe, Matrícula, Grupo, Segmento, Cota, Cliente, Valor Total, Status com badge oficial, Data Início, Data da Última Atualização (com indicador visual colorido e tempo relativo), Aguardando Pagamento.
  - Sem a coluna "Ações" (somente leitura, sem botões de edição ou exclusão acidental).
- **Permissões**:
  - Restrito a usuários com permissão `system:superadmin`.

### Arquivos Modificados / Criados
- `SalesApp.Api/DTOs/ContractUpdateSummaryResponse.cs`: DTO com as contagens das faixas de atualização.
- `SalesApp.Api/Utils/ContractMappingHelper.cs`: Helper unificado para mapeamento de entidades `Contract` em `ContractResponse`.
- `SalesApp.Api/Repositories/IMonitoringRepository.cs` e `MonitoringRepository.cs`: Métodos de cálculo de resumo por faixa e listagem paginada de contratos por atualização.
- `SalesApp.Api/Services/IMonitoringService.cs` e `MonitoringService.cs`: Camada de serviço para obtenção de métricas de atualização de contratos.
- `SalesApp.Api/Controllers/MonitoringController.cs`: Endpoints `GET /api/monitoring/contract-updates/summary` e `GET /api/monitoring/contract-updates`.
- `SalesApp.Api/Controllers/ContractsController.cs`: Refatoração do mapeamento de contratos para reutilizar `ContractMappingHelper`.
- `client/sales-dash/src/services/contractService.ts`: Tipos `ContractUpdateSummary`, `MonitoringContractsFilter` e funções `getContractUpdateSummary` e `getMonitoringContracts`.
- `client/sales-dash/src/components/Menu.tsx`: Subitem `Contratos` em `Monitoramento`.
- `client/sales-dash/src/App.tsx`: Rota `#/monitoring/contracts`.
- `client/sales-dash/src/components/Monitoring/MonitoringContractsPage.tsx` e `.css`: Componente e estilização da página de monitoramento de contratos.
- `SalesApp.Tests/Repositories/MonitoringRepositoryTests.cs`: Testes de repositório para o cálculo do resumo e filtro por tempo de atualização.
- `SalesApp.Tests/MonitoringControllerTests.cs`: Testes unitários do controller para os novos endpoints.
- `client/sales-dash/src/services/contractService.test.ts`: Testes unitários para as novas chamadas de API.
- `client/sales-dash/src/components/Monitoring/MonitoringContractsPage.test.tsx`: Testes de renderização, cards de resumo, filtros e tabela.
- `client/sales-dash/src/components/Menu.test.tsx`: Teste de visibilidade do subitem no menu.

---

## Central de Solicitações: Aprovação e Rejeição em Massa (Batch Resolution)

Permite aos aprovadores (administradores e superadministradores) selecionar múltiplas solicitações pendentes e executar aprovação ou rejeição em massa na Central de Solicitações (`/#/requests`).

### Comportamento e Regras
- **Ativação Condicional (> 3 Solicitações Pendentes)**:
  - Os checkboxes de seleção individual e a opção de "Selecionar todas" (Select All) no cabeçalho da tabela só são exibidos quando há **mais de 3 solicitações pendentes** (`pendingRequests.length > 3`).
  - Se houver 3 ou menos solicitações, o fluxo permanece no modo individual simples.
- **Barra de Ações em Lote**:
  - Exibida acima da tabela sempre que houver 1 ou mais solicitações selecionadas no modo em lote.
  - Exibe o contador de itens selecionados e os botões de ação:
    - **Aceitar Selecionadas**: abre modal de confirmação para aprovar os itens selecionados.
    - **Rejeitar Selecionadas**: abre modal de confirmação com campo opcional de motivo/comentário.
    - **Desmarcar todas**: limpa a seleção atual.
- **Modais de Confirmação**:
  - Tanto a aprovação quanto a rejeição em massa exigem confirmação explícita em modal antes da execução.
  - A rejeição em massa disponibiliza um campo de texto opcional para justificativa que será gravado em todas as solicitações rejeitadas do lote.
- **Resiliência e Tolerância a Falhas**:
  - O endpoint de resolução em lote processa cada solicitação individualmente de forma transacionada e isolada. Caso uma solicitação apresente falha, as demais válidas continuam sendo processadas e concluídas com sucesso.
  - A resposta da API e a notificação no frontend informam o total de solicitações bem-sucedidas e eventuais falhas.

### Arquivos Modificados
- `SalesApp.Api/DTOs/ApprovalDTOs.cs`: Novos DTOs `ResolveBatchApprovalDto`, `ResolveBatchApprovalResult` e `BatchFailureItem`.
- `SalesApp.Api/Services/IApprovalService.cs`: Assinatura do método `ResolveBatchAsync`.
- `SalesApp.Api/Services/ApprovalService.cs`: Implementação de `ResolveBatchAsync` e reutilização da lógica via `ResolveSingleInternalAsync`.
- `SalesApp.Api/Controllers/ApprovalRequestsController.cs`: Novo endpoint `POST /api/approval-requests/resolve-batch`.
- `client/sales-dash/src/services/apiService.ts`: Integração com o endpoint e tipagem da resposta.
- `client/sales-dash/src/components/RequestsPage.tsx`: Estado de seleção, checkboxes, barra de ações em lote e modais de confirmação.
- `SalesApp.IntegrationTests/Users/ApprovalRequestsControllerIntegrationTests.cs`: Testes de integração cobrindo aprovação em lote, rejeição em lote com comentário e tolerância a falhas parciais.
- `FEATURES.md`: Documentação técnica.

---

## Métrica Contratos Comercializados (12 meses): Exigência de ≥ 2 Parcelas Pagas e Renomeação do Label

Ajusta o critério de elegibilidade da métrica no Plano de Carreira e no simulador interativo, exigindo que o contrato possua ao menos 2 parcelas pagas (`paidMonths >= 2`), e atualiza o rótulo da métrica para **"Contratos comercializados (12 meses)"**.

### Comportamento e Regras
- **Critério de Inclusão ($\ge 2$ Parcelas Pagas)**:
  - Contratos vendidos na janela de 12 meses (incluindo o mês de referência da avaliação via `GetProductionWindow`) entram na métrica apenas se possuírem $\ge 2$ parcelas pagas inferidas ou simuladas (`paidMonths >= 2`).
  - Contratos com apenas 1 parcela paga (ex.: RT1 verde e RT2 amarelo, ou RT1 verde e RT2 não vencido/branco) **não são contabilizados**.
  - Ao simular a 2ª parcela (RT2) como verde no modo Simulador, o contrato atinge 2 parcelas pagas e é imediatamente somado ao valor da métrica.
  - Se o usuário desmarcar o RT2 (tornando-o amarelo) ou resetar a simulação, o contrato volta a não ser somado.
- **Status Elegíveis Mantidos**:
  - Contratos com status `[Ativo, Atrasado 1, Atrasado 2, Atrasado 3, Cancelado]` são elegíveis desde que tenham $\ge 2$ parcelas pagas (ex.: um contrato de 3 ou mais meses que pagou RT1 e RT2 mas atrasou parcelas posteriores continua contabilizado).
  - Contratos com status `Desistente` e `Aguardando Pagamento` continuam excluídos.
- **Retenção Inalterada**:
  - As métricas de retenção (`Retenção Estrita 15 meses`, `Retenção Normal`, etc.) permanecem **100% inalteradas**, sem qualquer exigência de parcelas pagas mínimas.
- **Renomeação do Rótulo**:
  - Rótulo alterado de `"Contratos Comercializados"` para **`"Contratos comercializados (12 meses)"`** no card de métricas consolidadas, tooltips informativos, avaliador de regras e no arquivo `career-plan.json`.

### Arquivos Modificados
- `SalesApp.Api/Models/Contract.cs`: Propriedade `[NotMapped] public int? SimulatedPaidMonths` para carregar parcelas pagas simuladas em memória.
- `SalesApp.Api/CareerPlan/ContractSimulation.cs`: Mapeamento de `dto.PaidMonths` para `clone.SimulatedPaidMonths`.
- `SalesApp.Api/CareerPlan/ContractEligibility.cs`: Sobrecarga `CalculateInferredPaidMonths(Contract contract, DateTime referenceDate)` respeitando simulação.
- `SalesApp.Api/CareerPlan/CareerMetricsCalculator.cs`: `ComputeCommercializedProduction` verifica `paid >= minPaidMonths` ($\ge 2$).
- `SalesApp.Api/CareerPlan/CareerRuleEvaluator.cs`: Descrição atualizada para `"Contratos comercializados (12 meses)"`.
- `SalesApp.Api/CareerPlan/career-plan.json`: Label atualizado para `"Contratos comercializados (12 meses) ≥ Meta"`.
- `client/sales-dash/src/components/careerPlanMetrics.ts`: Label e tooltip atualizados.
- `SalesApp.Tests/CareerPlan/CareerMetricsCalculatorTests.cs`: Teste unitário cobrindo exclusão com 1 parcela paga e inclusão com $\ge 2$ pagas.
- `client/e2e-test/e2e/contract_rt_tracking.spec.ts`: Teste E2E cobrindo a atualização dinâmica da métrica no simulador.
- `FEATURES.md`: Documentação técnica da funcionalidade.

---

## Simulação Interativa de Parcelas RT2 a RT6 no Acompanhamento de Contratos e Sincronização com RT Atual

Permite simular individualmente as parcelas de RT2 a RT6 na tabela de acompanhamento de contratos do Plano de Carreira (quando o modo "Simulador" está ativo), aplicando regras de integridade de consórcio e sincronização bidirecional com a coluna **RT Atual**.

### Comportamento e Regras
- **Modo Simulador Interativo**:
  - Ao ativar o botão "Simulador", as células de parcelas decorridas (RT2 a RT6) e a célula "RT Atual" tornam-se botões clicáveis com visual interativo (borda tracejada, efeito hover e transição suave).
  - Células futuras (em branco) além da régua decorrida também podem ser clicadas para simular ativação e adiantamento de pagamentos futuros.
- **RT1 Imutável (Verde)**:
  - No consórcio, a 1ª parcela (RT1) é paga compulsoriamente no ato do fechamento da venda. Permanece fixada em verde com tooltip indicativo, não podendo ser alternada para inadimplente.
- **Acúmulo de Atraso no Final ("Atrasado Acumulado no Final")**:
  - No fluxo de pagamento de consórcio, a inadimplência acumula-se sequencialmente nas parcelas mais recentes.
  - Ao clicar em uma parcela e torná-la amarela (em atraso), todas as parcelas anteriores são mantidas ou convertidas para verde (pagas), e as parcelas subsequentes ativas passam a amarelo.
  - Ao clicar em uma parcela amarela e torná-la verde (paga), essa parcela e todas as anteriores são marcadas como verde (pagas).
- **Sincronização Bidirecional com RT Atual**:
  - Se todas as parcelas decorridas estiverem verdes (0 em atraso) $\rightarrow$ RT Atual torna-se **Em Dia** (Verde).
  - Se houver 1 ou mais parcelas em atraso (amarelas) $\rightarrow$ RT Atual torna-se **Em Atraso** (Vermelho).
  - Clicar diretamente no RT Atual:
    - Se estiver Vermelho $\rightarrow$ transiciona para Verde e todas as parcelas em atraso tornam-se Verdes.
    - Se estiver Verde $\rightarrow$ transiciona para Vermelho e a última parcela decorrida torna-se Amarela.
- **Mapeamento de Status e Recalculo do Plano de Carreira**:
  - A quantidade de meses em atraso simulados mapeia dinamicamente o status do contrato para o cálculo do Plano de Carreira:
    - 0 atrasadas $\rightarrow$ `Ativo`
    - 1 atrasada $\rightarrow$ `Late1` (Atrasado 1)
    - 2 atrasadas $\rightarrow$ `Late2` (Atrasado 2)
    - 3 atrasadas $\rightarrow$ `Late3` (Atrasado 3)
    - 4+ atrasadas $\rightarrow$ `Defaulted` (Cancelado/Inadimplente)
  - Recalcula instantaneamente as métricas de retenção (normal e estrita), produção ativa ($\ge 2$ pagas) e contratos comercializados no resumo do consultor.
- **Indicação Visual e Reset**:
  - Linhas com contratos simulados exibem indicador visual discreto e o badge de status reflete o status simulado.
  - Desativar o Simulador ou restaurar o estado original reseta imediatamente todas as projeções em memória.

### Arquivos Modificados / Criados
- `client/sales-dash/src/components/ContractRtSimulationLogic.ts`: Lógica pura e determinística das transições de estado (`computeNextRtCellState`, `computeNextCurrentCellState`, `deriveSimulationState`).
- `client/sales-dash/src/components/ContractRtSimulationLogic.test.ts`: Testes unitários para todas as transições e regras de negócio.
- `client/sales-dash/src/components/ContractRtTable.tsx`: Renderização das células clicáveis, tooltips e integração com `onSimulateContract`.
- `client/sales-dash/src/components/CareerPlanPage.css`: Estilização das células interativas em modo simulador.
- `client/sales-dash/src/services/careerPlanService.ts`: Tipagem `ContractRtOverride` com `simulatedStatus`, `overdueMonths`, `paidMonths` e `simulatedRts`.
- `SalesApp.Api/DTOs/CareerPlanDTOs.cs`: DTO `ContractRtOverrideDto` com suporte aos campos estendidos de simulação.
- `SalesApp.Api/CareerPlan/ContractSimulation.cs`: Mapeamento de overrides com suporte a simulação detalhada por status e parcelas.
- `SalesApp.Api/Services/CareerPlanService.cs`: Injeção de status canônicos e aplicação de overrides no motor de cálculo.
- `SalesApp.Tests/CareerPlan/ContractSimulationTests.cs`: Testes unitários de backend para as regras de simulação.
- `FEATURES.md`: Documentação técnica da funcionalidade.

---

## Contabilização de Parcelas Decorridas e Pagas por Mês de Competência no Consórcio (RT1 a RT6 e Plano de Carreira)

Ajuste da regra de negócio para cálculo de parcelas decorridas e inferência de parcelas pagas no Plano de Carreira e no Acompanhamento de Contratos (RT1 a RT6 e RT Atual), alinhando a plataforma à mecânica real de consórcio: todo contrato paga a 1ª parcela imediatamente no ato do fechamento (mês da venda).

### Comportamento e Regras
- **1ª Parcela no Mês da Venda (Ato da Contratação)**:
  - Todo contrato emitido no mês de venda $M$ possui obrigatoriamente a 1ª parcela paga no ato. Se o cliente não pagar em até 10 dias, o contrato fica como `AwaitingPayment` e posteriormente transiciona para `Desistente`. Logo, qualquer contrato elegível na tabela RT (`Ativo`, `Late1`, `Late2`, `Late3`, `Defaulted`) tem a 1ª parcela (RT1) como paga (verde).
- **2ª Parcela em Diante (Meses Subsequentes)**:
  - No mês seguinte $M+1$ (após o dia 15 de fechamento), vence a 2ª parcela.
  - Para contratos com status `Ativo`, ambas as parcelas decorridas constam como pagas (RT1 = Verde e RT2 = Verde).
  - Para contratos com status em atraso (ex.: `Late1`, como contratos de outubro avaliados em novembro), a 1ª parcela consta como paga e a 2ª parcela em atraso (RT1 = Verde e RT2 = Amarelo).
- **Mês Calendário Integral da Venda**:
  - Toda venda ocorrida no mês calendário (do dia 01 ao dia 31, como vendas em 08/10, 15/10 ou 31/10) inicia sua 1ª parcela no mês da venda. Eliminada a dedução de mês que ocorria quando o dia da venda era numericamente superior ao dia 15.
- **Impacto no Plano de Carreira e Métricas Consolidadas**:
  - Contratos vendidos em outubro possuem 2 parcelas pagas no fechamento de novembro, atingindo o critério de elegibilidade ($\ge 2$ parcelas pagas) para as métricas `Prod. Ativa 12m (≥ 2 pagas)` e `Contratos Comercializados`.
  - A tabela RT renderiza fielmente o histórico de parcelas decorridas e pagas para cada competência.

### Arquivos Modificados
- `SalesApp.Api/CareerPlan/CareerReferenceDate.cs`: Adição de `CalculateDueInstallments` baseado em mês de competência da venda e fechamento (dia 15).
- `SalesApp.Api/CareerPlan/ContractPaymentTracking.cs`: Atualização do `BuildRtRow` e `CalculateRtCells` para utilizar `dueInstallments`.
- `SalesApp.Api/CareerPlan/ContractEligibility.cs`: Atualização de `CalculateInferredPaidMonths` considerando parcelas decorridas a partir do mês da venda.
- `SalesApp.Api/CareerPlan/CareerMetricsCalculator.cs`: Conexão de `ComputeCommercializedProduction` e `ComputeActiveProduction` com a apuração de parcelas decorridas.
- `SalesApp.Tests/CareerPlan/CareerReferenceDateTests.cs`: Testes unitários para `CalculateDueInstallments`.
- `SalesApp.IntegrationTests/CareerPlan/CareerPlanControllerTests.cs`: Testes de integração validando os cenários de Maria da Conceição, Zago e Ronaldo de Moura avaliados em novembro com 2 parcelas decorridas.
- `client/e2e-test/e2e/contract_rt_tracking.spec.ts`: Teste E2E cobrindo a exibição das células RT1 a RT6 (2 parcelas verdes para Ativo, 1 verde e 1 amarela para Atrasado 1), cálculo de RT Atual e simulação interativa no navegador.
- `client/e2e-test/playwright.config.ts`: Registro do teste E2E na suíte de testes.
- `FEATURES.md`: Registro da funcionalidade.

---

## Solicitação de Atribuição de Contratos Já Atribuídos

Permite que um consultor solicite a transferência de atribuição para si mesmo quando tentar atribuir um contrato que já pertence a outro usuário através de **Meus Contratos > Novo**. A transferência é submetida ao fluxo de aprovação e pode ser autorizada pelo superior imediato do solicitante ou pelo proprietário da matrícula do contrato.

### Comportamento e Regras
- **Identificação no Modal ([MyContractsPage.tsx](client/sales-dash/src/components/MyContractsPage.tsx))**:
  - Ao buscar um contrato pelo número em *Meus Contratos > Novo*, caso o contrato já esteja atribuído a outro usuário (`userId !== currentUser.id`), o modal exibe um alerta indicando o dono atual e altera o botão de ação para **"Solicitar Atribuição"**.
  - A seleção de matrícula do usuário é ocultada no caso de solicitação de transferência, pois a matrícula original do contrato é preservada após a transferência.
  - Caso o contrato já pertença ao próprio usuário logado, o modal exibe informativo e desabilita o botão como "Já Atribuído".
- **Fluxo de Aprovação ([ApprovalService.cs](SalesApp.Api/Services/ApprovalService.cs))**:
  - Novo tipo de solicitação: `ApprovalRequestType.RequestContractTransfer`.
  - **Bloqueio de Duplicidade Concorrente**: Se já houver uma solicitação pendente (`Pending`) de transferência para o mesmo contrato, o sistema bloqueia novas solicitações até a resolução da existente.
  - **Quem Pode Aprovar (`CanUserApproveRequestAsync`)**:
    - SuperAdmin.
    - **Usuário Acima**: Superior imediato do solicitante (`requester.ParentUserId == callerId`).
    - **Dono da Matrícula**: Proprietário ativo da matrícula atual do contrato (`UserMatriculas.IsOwner == true`).
  - **Regra de Aprovação Alternativa (OU)**: Qualquer um dos aprovadores elegíveis (superior ou dono da matrícula) que aprovar primeiro efetiva imediatamente a transferência do contrato para o solicitante. Se for rejeitada, a solicitação é finalizada e o contrato permanece com o dono atual.
  - **Desduplicação de Solicitação**: Quando o superior imediato do solicitante e o dono da matrícula forem a **mesma pessoa**, o sistema garante que apenas **uma única solicitação** apareça na fila de pendências dele.
  - **Efetivação da Transferência (`ExecuteActionAsync`)**:
    - O contrato tem `UserInternalId` atualizado para o consultor solicitante.
    - A matrícula original do contrato (`MatriculaId`) é preservada intacta.
- **Central de Solicitações ([RequestsPage.tsx](client/sales-dash/src/components/RequestsPage.tsx))**:
  - Exibe o tipo "Solicitação de Atribuição de Contrato" com badge dedicado.
  - Formata os detalhes exibindo o número do contrato e o dono atual.

### Arquivos Modificados
- `SalesApp.Api/Models/ApprovalRequestStatus.cs`: Adição de `ApprovalRequestType.RequestContractTransfer`.
- `SalesApp.Api/DTOs/ApprovalDTOs.cs`: Adição de `RequestContractTransferPayload`.
- `SalesApp.Api/Services/ApprovalService.cs`: Validações de criação, verificação de duplicidade, regras de aprovação (superior e dono da matrícula com desduplicação) e transferência do contrato mantendo a matrícula original.
- `client/sales-dash/src/components/MyContractsPage.tsx`: Detecção de contrato atribuído a outro consultor, exibição de alerta explicativo e botão "Solicitar Atribuição" com disparo de `createApprovalRequest`.
- `client/sales-dash/src/components/RequestsPage.tsx`: Suporte a exibição e formatação de `RequestContractTransfer`.
- `SalesApp.IntegrationTests/Users/ApprovalRequestsControllerIntegrationTests.cs`: Testes de integração cobrindo criação, bloqueio de duplicidade, aprovação pelo superior, aprovação pelo dono da matrícula, desduplicação quando superior == dono, e rejeição.
- `FEATURES.md`: Registro da funcionalidade.

---

## Atribuição Automática de Novos Contratos do Ava Pro ao Dono da Matrícula & Central de Preferências

Permite que novos contratos importados do Ava Pro / PowerBI sejam atribuídos automaticamente ao usuário proprietário da matrícula correspondente (`IsOwner = true`), controlado individualmente por uma Feature Flag nas preferências do usuário.

### Comportamento e Regras
- **Atribuição Automática de Novos Contratos ([ImportExecutionService.cs](SalesApp.Api/Services/ImportExecutionService.cs))**:
  - Aplicável estritamente a **novos contratos** (`existingContract == null`). Contratos já existentes no sistema permanecem intocáveis, preservando qualquer atribuição prévia.
  - Ao identificar a matrícula do contrato importado, localiza o proprietário registrado em `UserMatricula` (`IsOwner = true`).
  - Se o proprietário possuir a preferência `AutoAssignNewContractsToMatriculaOwner = true`, o contrato é criado com `UserInternalId` definido para o ID interno desse proprietário.
  - Se a matrícula não tiver dono definido ou se o proprietário tiver a flag desativada (`false`), o contrato novo é criado sem usuário atribuído (`UserInternalId = null`), permitindo atribuição manual posterior.
  - Implementado cache local (`matriculaOwnerCache`) em lote para otimizar importações volumosas sem chamadas redundantes ao banco.
- **Carregamento de Proprietário com Entidade do Usuário ([UserMatriculaRepository.cs](SalesApp.Api/Repositories/UserMatriculaRepository.cs))**:
  - `GetOwnerByMatriculaIdAsync` atualizado com `.Include(m => m.User)` para garantir que os dados e preferências do usuário proprietário sejam carregados corretamente.
- **Feature Flag no Usuário & API de Preferências ([User.cs](SalesApp.Api/Models/User.cs), [AppDbContext.cs](SalesApp.Api/Data/AppDbContext.cs), [UsersController.cs](SalesApp.Api/Controllers/UsersController.cs))**:
  - Nova coluna booleana `AutoAssignNewContractsToMatriculaOwner` (padrão `true` / ativado) na tabela `Users`.
  - Migration dedicada `20261118150000_AddAutoAssignNewContractsToMatriculaOwnerToUser` com ativação padrão para todos os usuários existentes e novos.
  - Endpoints `GET /api/users/me/preferences` e `PUT /api/users/me/preferences` e DTOs `UserPreferencesResponse` e `UpdateUserPreferencesRequest` atualizados.
- **Central de Preferências & Menu Lateral ([Menu.tsx](client/sales-dash/src/components/Menu.tsx), [PreferencesPage.tsx](client/sales-dash/src/components/PreferencesPage.tsx))**:
  - Item **"Meu Usuário"** no menu lateral transformado em menu retrátil (Accordion) com subitens **"Perfil"** (`#/my-profile`) e **"Preferências"** (`#/preferences`).
  - Nova página de Preferências construída em Mantine UI com switches ON/OFF, feedback instantâneo e tratamento de erros:
    - *Atribuir novos contratos do Ava Pro ao dono da matrícula* (`autoAssignNewContractsToMatriculaOwner`).
    - *Tratar cotas ativas sem pagamento como aguardando pagamento* (`treatUnpaidActiveAsAwaitingPayment`).
    - *Incluir usuários inativos nos filtros* (`includeInactiveUsersInFilter`).

### Arquivos Modificados / Criados
- `SalesApp.Api/Models/User.cs`: Adição da propriedade `AutoAssignNewContractsToMatriculaOwner`.
- `SalesApp.Api/Data/AppDbContext.cs`: Configuração de default value `true` na entidade `User`.
- `SalesApp.Api/Migrations/20261118150000_AddAutoAssignNewContractsToMatriculaOwnerToUser.cs`: Migration do banco de dados.
- `SalesApp.Api/DTOs/UserPreferencesDTOs.cs` e `UserResponse.cs`: Suporte ao campo na transferência de dados.
- `SalesApp.Api/Controllers/UsersController.cs`: Leitura e atualização da nova preferência.
- `SalesApp.Api/Repositories/UserMatriculaRepository.cs`: Carregamento ansioso (`.Include(m => m.User)`) do proprietário.
- `SalesApp.Api/Services/ImportExecutionService.cs`: Lógica de verificação da flag e atribuição de novos contratos com cache.
- `client/sales-dash/src/services/apiService.ts`: Tipagem `UserPreferences` atualizada.
- `client/sales-dash/src/components/Menu.tsx`: Menu retrátil "Meu Usuário" com "Perfil" e "Preferências".
- `client/sales-dash/src/components/PreferencesPage.tsx` e `App.tsx`: Criação da página de preferências e roteamento `#/preferences`.
- `SalesApp.Tests/UsersControllerTests.cs`, `UserMatriculaIsOwnerTests.cs`, `AutoAssignMatriculaOwnerTests.cs`, `PreferencesPage.test.tsx`: Testes de unidade e integração.
- `FEATURES.md`: Registro da funcionalidade.

---

## Validação Rápida de Credenciais (Fail-Fast) ao Clicar em "Extrair" Manualmente e Otimização de Login no AVA PRO

Reduz drasticamente o tempo de validação de senha no AVA PRO (de 45s–120s para ~4–8s) e executa uma pré-validação rápida ao clicar em **"Extrair"** manualmente, retornando o erro de senha inválida imediatamente na interface sem enfileirar jobs fadados ao erro no SQS / Fargate Spot.

### Comportamento e Regras
- **Verificação Rápida de Login (`verifyCredentialsOnly` em [pbi-scraper/auth.js](pbi-scraper/auth.js) e `/test-auth` em [pbi-scraper/server.js](pbi-scraper/server.js))**:
  - O endpoint `POST /test-auth` passa a validar exclusivamente a autenticação no AVA PRO (captura do `avaJwt` em `bifrost/login`), sem navegar para `/dashboard` e sem aguardar até 120s pelo carregamento do iframe/token `MWCToken` do PowerBI.
  - Quando chamado com `useCache = true` (pré-validação do botão **Extrair**), reutiliza credenciais já validadas em memória para o mesmo par `(matrícula, hash da senha)` instantaneamente (`<5ms`).
- **Remoção de Esperas Desnecessárias e Correção de Falso-Positivo no DOM ([pbi-scraper/auth.js](pbi-scraper/auth.js) e [pbi-scraper/captureTemplate.js](pbi-scraper/captureTemplate.js))**:
  - Navegação inicial usa `waitUntil: 'domcontentloaded'` aguardando apenas os inputs visíveis do formulário.
  - Removido o bloqueio fixo de 8s em `page.waitForNavigation({ waitUntil: 'networkidle2', timeout: 8000 })` após o clique em "Entrar" (que sempre estourava os 8s quando a senha estava incorreta, pois SPAs não navegam em falha de login).
  - Adicionado `findLoginErrorInCandidates` e `collectPageErrorCandidates`, ignorando instruções estáticas do formulário que contêm a palavra `"senha"` (como `"Insira a sua matrícula de consultor e a senha cadastrada."` e `"Esqueceu sua senha?"`) para detectar imediatamente alertas reais de erro no DOM ou respostas HTTP de falha do `bifrost`.
- **Fail-Fast ao Clicar em "Extrair" Manualmente e Diagnóstico Específico de Erro ao Salvar ([ScrapeController.cs](SalesApp.Api/Controllers/ScrapeController.cs), [PbiScraperClient.cs](SalesApp.Api/Services/PbiScraperClient.cs), [apiService.ts](client/sales-dash/src/services/apiService.ts) e [ScrapeDashboard.tsx](client/sales-dash/src/components/Scrape/ScrapeDashboard.tsx))**:
  - Antes de criar uma execução (`Running`) e enfileirar no SQS/Fargate, `TriggerScrape` (`POST /api/scrape/jobs/{configId}`) valida a credencial via `TestAuthAsync(..., useCache: true)` (timeout de 25s).
  - Se a senha estiver incorreta/expirada, marca `CredentialStatus = "wrong-password"` no banco, retorna `400 BadRequest` imediatamente e o frontend exibe o erro + atualiza o badge da conta para **`Senha Expirada / Inválida`** na hora.
  - Em `SaveConfig` e `TriggerScrape`, o backend classifica o erro com `errorType` (`"wrong-password"`, `"timeout"`, `"auth-error"`), diferenciando explicitamente **Senha Inválida ou Expirada no AVA PRO**, **Timeout ao Validar Senha no AVA PRO** e **Erro Técnico na Validação do AVA PRO**.
  - Corrigido o wrapper `apiService.post/get/put/delete` (que antes descartava `error.response.data` e `steps` ao lançar `new Error(...)` no `fetch`), garantindo que o modal de diagnóstico passo a passo e a mensagem detalhada do backend sejam exibidos ao salvar uma conta com `"Validar credenciais ao salvar"` ativo.
  - Em `GetMyConfigs` (`GET /api/scrape/configs/me`), são retornados exclusivamente os vínculos de conta remotos (`OutputMode == "sqs"`), ocultando vínculos locais (`"direct"`). Usuários `superadmin` visualizam todos os vínculos remotos cadastrados no sistema (independentemente do `UserInternalId`), enquanto usuários `admin` visualizam apenas os próprios vínculos remotos.

---

## Inferência de 1ª Parcela Paga em RTs e Parcelas Pagas para Contratos Não-Desistentes

Garante que contratos elegíveis já pagos (com `HasPayment != false` e status diferente de `Desistente` e `AwaitingPayment`) sempre tenham a 1ª parcela inferida como paga tanto na tabela visual de acompanhamento de RTs (`RT1`) quanto no cálculo de meses pagos inferidos (`CalculateInferredPaidMonths`), mesmo quando a quantidade de parcelas em atraso é igual ou superior à idade do contrato em meses.

### Comportamento e Regras
- **Tabela de Acompanhamento RT ([ContractPaymentTracking.cs](SalesApp.Api/CareerPlan/ContractPaymentTracking.cs))**:
  - `BuildRtRow` considera `firstInstallmentPaid = true` para todo contrato com `HasPayment != false` e status diferente de `Desistente` e `AwaitingPayment` (não mais restrito a contratos `Active`).
  - `CalculateRtCells`: quando `firstInstallmentPaid == true`, garante ao menos `1` parcela paga (`paidMonths = Math.Max(1, safeAge - safeOverdue)`) e posiciona todas as parcelas em atraso logo após as pagas (`displayAge = Math.Max(safeAge, paidMonths + safeOverdue)`). Exemplo: contrato de idade `3` meses com status `Late3` (`3` parcelas em atraso) exibe **`V-A-A-A`** (`RT1` verde, `RT2..RT4` amarelos, `RT5..RT6` em branco) e `PaidMonths = 1`.
  - O status do contrato (`Late3` / Atrasado) e a coluna **`RT ATUAL`** (`Overdue` / vermelho — Inadimplente) permanecem inalterados e seguem contabilizando negativamente na retenção.
- **Elegibilidade e Métricas ([ContractEligibility.cs](SalesApp.Api/CareerPlan/ContractEligibility.cs) e [CareerMetricsCalculator.cs](SalesApp.Api/CareerPlan/CareerMetricsCalculator.cs))**:
  - `CalculateInferredPaidMonths(ageMonths, statusName, hasPayment = true)` garante no mínimo `1` parcela paga para contratos pagos não-`Desistente` e não-`AwaitingPayment`, inclusive quando `age == 0` ou `overdue >= age`.

### Arquivos Modificados
- `SalesApp.Api/CareerPlan/ContractPaymentTracking.cs`: Inferência de 1ª parcela paga para contratos elegíveis em `CalculateRtCells` e `BuildRtRow`.
- `SalesApp.Api/CareerPlan/ContractEligibility.cs`: Inferência mínima de 1 parcela paga em `CalculateInferredPaidMonths` e repasse de `HasPayment != false` em `IsEligible`.
- `SalesApp.Api/CareerPlan/CareerMetricsCalculator.cs`: Repasse explícito de `c.HasPayment != false` para `CalculateInferredPaidMonths`.
- `SalesApp.Tests/CareerPlan/ContractPaymentTrackingTests.cs` e `SalesApp.Tests/CareerPlan/ContractEligibilityTests.cs`: Atualização e ampliação dos testes unitários (incluindo cenário do contrato `1100674789`).
- `FEATURES.md`: Registro da regra atualizada.

---

## Arquitetura de Cancelamento Cooperativo de Extrações PowerBI (`Run` e `Job`)

Permite que administradores `superadmin` cancelem extrações PowerBI em andamento (`Pending` ou `Running`) diretamente pela interface, interrompendo imediatamente workers locais (Docker `pbi-scraper`) e workers remotos (ECS Fargate / SQS), descartando dados parciais e removendo checkpoints.

### Comportamento e Regras
- **Endpoints & RBAC (`ScrapeController.cs`, `ScrapeOrchestrator.cs`)**:
  - `POST /api/scrape/runs/{runId}/cancel` e `POST /api/scrape/jobs/{jobId}/cancel` protegidos estritamente por `[Authorize(Roles = "superadmin")]`.
  - Ao cancelar, `ScrapeOrchestrator` grava sinal de cancelamento no DynamoDB (`PK = CANCEL#JOB#{jobId}`, `SK = SIGNAL`, TTL de 24h) + fallback em memória, atualiza o histórico para status terminal `Cancelled`, e notifica o worker local via `POST /jobs/{jobId}/cancel` autenticado com `X-Worker-Secret`.
  - Callbacks HTTP tardios (`HandleCallbackAsync`) e resultados SQS (`SqsResultBackgroundConsumerService`) de jobs cancelados são ignorados sem acionar importação de CSV.
- **Worker Remoto Fargate & Worker Local (`pbi-scraper`)**:
  - Role IAM `pbi-scraper-task-role` atualizada com `dynamodb:GetItem` em `pbi_scrape_logs` e `dev-pbi_scrape_logs`.
  - `worker.js` checa `CANCEL#JOB#{jobId}` antes de iniciar o navegador e faz polling a cada 8s durante a execução, acionando `AbortController`.
  - `server.js` mantém `activeJobControllers` e `cancelledJobsSet` para abortar imediatamente jobs ativos ou descartar pendentes na `PQueue`.
  - `cancellationHelper.js`, `auth.js`, `captureTemplate.js`, `extractorConsultor.js`, `extractor.js` e `scrape.js` propagam `AbortSignal` para requisições HTTP `axios`, pausas (`sleepAbortable`, interrompendo inclusive backoff de HTTP 429) e fechamento imediato do navegador Puppeteer.
  - Ao cancelar: descarta dados parciais (sem gerar/enviar CSV ao S3), limpa o checkpoint da matrícula (`clearCheckpoint`), remove a mensagem da fila de jobs SQS e publica notificação `Cancelled`.
- **Interface React (`ScrapeDashboard.tsx`, `ScrapeRunDetailPage.tsx`, `scrapeService.ts`)**:
  - Status dedicado **`Cancelado`** (badge laranja + filtro na listagem).
  - Botão **"Cancelar"** para `superadmin` no *Histórico de Extrações* (`RunId`), em *Vínculos de Contas* (quando a matrícula possui execução ativa) e no cabeçalho/linhas de job em *Detalhes da Execução* (`RunId` e `JobId`), com polling automático enquanto houver jobs ativos.

### Arquivos Modificados
- `SalesApp.Api/Services/ScrapeDynamoLogService.cs`: Sinalização `CANCEL#JOB#{jobId}`, prioridade terminal e `ComputeFinalStatus` com suporte a `Cancelled`.
- `SalesApp.Api/Services/ScrapeOrchestrator.cs`: Métodos `CancelRunAsync`, `CancelJobAsync` e guarda de cancelamento em `HandleCallbackAsync`.
- `SalesApp.Api/Services/SqsResultBackgroundConsumerService.cs`: Tratamento e descarte imediato de jobs cancelados sem importação S3.
- `SalesApp.Api/Services/PbiScraperClient.cs` e `SalesApp.Api/Controllers/ScrapeController.cs`: Endpoints `superadmin` de cancelamento e client HTTP para `/jobs/{jobId}/cancel`.
- `pbi-scraper/cancellationHelper.js`, `auth.js`, `captureTemplate.js`, `extractorConsultor.js`, `extractor.js`, `scrape.js`, `server.js`, `worker.js`, `package.json`: Cancelamento cooperativo com `AbortController`, `@aws-sdk/client-dynamodb`, fechamento de Puppeteer e limpeza de checkpoint.
- `client/sales-dash/src/services/scrapeService.ts`, `ScrapeDashboard.tsx`, `ScrapeRunDetailPage.tsx`: Botões de cancelamento, badge `Cancelado` e atualização periódica.
- `SalesApp.Tests/Services/ScrapeCancellationTests.cs` e `pbi-scraper/test-cancellation.js`: Testes unitários.
- `FEATURES.md`: Registro da documentação.

---

## Isolamento E2E, Paginação e Poda de Snapshots no Cache DynamoDB do Plano de Carreira

Elimina gargalos de latência (`GetConsultantsList` de 18,3s para ~1ms) e falhas de idempotência no Run 2 do Plano de Carreira ao isolar dados efêmeros de testes E2E em memória, implementar paginação completa e podar snapshots órfãos no DynamoDB.

### Comportamento e Regras
- **Isolamento em Memória para Ambiente `E2E`**:
  - `DynamoDbCareerPlanSnapshotRepository` e `DynamoDbCareerPlanEvaluationCacheRepository` utilizam exclusivamente o repositório em memória (`_inMemoryFallback`) quando `ASPNETCORE_ENVIRONMENT=E2E`, evitando poluição da tabela `dev-salesapp-data-cache` com GUIDs descartáveis entre execuções e mantendo persistência instantânea entre Run 1 e Run 2 sem chamadas de rede à AWS.
- **Paginação, Cache em Memória e Poda de Chaves Órfãs (Dev/Produção)**:
  - `GetLatestSnapshotsAsync()` passa a paginar consultas com `ExclusiveStartKey`/`LastEvaluatedKey` e mantém cache em memória sincronizado por 5 minutos (invalidado imediatamente ao recalcular).
  - `SaveSnapshotsAsync()` executa poda automática de chaves antigas sob `PK = CAREER_SNAPSHOT#LATEST` que não fazem mais parte dos consultores ativos, impedindo crescimento descontrolado da partição no DynamoDB.
- **Saneamento e Estabilidade E2E**:
  - Removidos 3.606 registros órfãos de `CAREER_SNAPSHOT#LATEST` acumulados em `dev-salesapp-data-cache`.
  - Timeout explícito de `15000ms` aplicado na verificação inicial da tabela em `career_plan_progression.spec.ts`.

### Arquivos Modificados
- `SalesApp.Api/CareerPlan/Repositories/DynamoDbCareerPlanSnapshotRepository.cs`: Isolamento `E2E`, cache de 5m, paginação por `LastEvaluatedKey` e poda de chaves órfãs.
- `SalesApp.Api/CareerPlan/Repositories/DynamoDbCareerPlanEvaluationCacheRepository.cs`: Isolamento `E2E` em memória.
- `client/e2e-test/e2e/career_plan_progression.spec.ts`: Timeout explícito na renderização do cabeçalho da tabela.
- `FEATURES.md`: Registro da documentação.

---

## Blindagem de Endpoints Internos do Scraper (`X-Worker-Secret` + Nginx + Anti-Path Traversal) e Resiliência do Consumidor SQS/SQLite

Protege os endpoints internos de callback/importação do PowerBI Extractor contra acessos externos não autenticados e ataques de Path Traversal, adiciona permissão IAM `sqs:ChangeMessageVisibility` no Fargate e elimina locks no SQLite e picos de memória causados por expiração prematura de visibilidade no SQS.

### Comportamento e Regras
- **Autenticação Fail-Closed por `X-Worker-Secret`**:
  - Os endpoints `PUT /api/scrape/callback` e `POST /api/scrape/import-from-s3` em `ScrapeController` passam a exigir obrigatoriamente o header `X-Worker-Secret` validado em tempo constante (`CryptographicOperations.FixedTimeEquals`) via helper `IsWorkerSecretValid`.
  - Se `PbiScraper:WorkerSecret` / `WORKER_SECRET` não estiver configurado ou não coincidir, a requisição é rejeitada com `401 Unauthorized` antes de gravar logs no DynamoDB ou tocar no sistema de arquivos.
  - `pbi-scraper/server.js` e `pbi-scraper/worker.js` enviam automaticamente o header `X-Worker-Secret` lido de `WORKER_SECRET`.
- **Bloqueio Externo no Nginx**:
  - `nginx.conf` bloqueia com HTTP `403` qualquer requisição externa destinada a `^/api/scrape/callback/?$` (case-insensitive), preservando a comunicação interna da rede Docker (`http://salesapp-api:5000`) e o fluxo assíncrono via SQS em produção.
- **Proteção contra Path Traversal (`ScrapeOrchestrator.TryResolveSafeOutputPath`)**:
  - Valida que `result.FileRelativePath` não é absoluto, não contém segmentos `..` e resolve estritamente dentro de `_outputDir` via `Path.GetFullPath`, retornando falha explícita caso contrário.
- **Resiliência SQS, Permissão IAM e Prevenção de Locks no SQLite**:
  - Role IAM `pbi-scraper-task-role` (`pbi-scraper-task-policy`) atualizada com `sqs:ChangeMessageVisibility`, habilitando o heartbeat de visibilidade de jobs longos no Fargate.
  - Filas SQS de resultados (`hdev-sales-dash` e `dev-hdev-sales-dash`) configuradas com `VisibilityTimeout = 600` segundos.
  - `SqsResultBackgroundConsumerService` atualizado para processar 1 mensagem por vez (`MaxNumberOfMessages = 1`, `VisibilityTimeout = 600`), renovar a visibilidade a cada 90 segundos enquanto importa o CSV do S3, serializar escritas com `SemaphoreSlim(1, 1)` e descartar entregas duplicadas por `JobId` via cache de idempotência de 6 horas.
- **TTL e Saneamento de Logs**:
  - Confirmado TTL de 30 dias (`TimeToLiveStatus = ENABLED` no atributo `TTL`) na tabela DynamoDB `pbi_scrape_logs` e removidos os registros falsos gerados por varredura externa.

### Arquivos Modificados
- `SalesApp.Api/Controllers/ScrapeController.cs`: Autenticação obrigatória fail-closed via `X-Worker-Secret`.
- `SalesApp.Api/Services/ScrapeOrchestrator.cs`: Helper `TryResolveSafeOutputPath` e bloqueio de path traversal.
- `SalesApp.Api/Services/SqsResultBackgroundConsumerService.cs`: Consumo unitário (`MaxNumberOfMessages = 1`), heartbeat SQS a cada 90s, `SemaphoreSlim` e guarda de idempotência por `JobId`.
- `pbi-scraper/server.js` e `pbi-scraper/worker.js`: Envio do header `X-Worker-Secret`.
- `nginx.conf`: Bloqueio externo `403` para `/api/scrape/callback`.
- `docker-compose.yml` e `docker-compose.prod.yml`: Mapeamento das variáveis `PbiScraper__WorkerSecret` e `WORKER_SECRET`.
- `SalesApp.Tests/Services/ScrapeCallbackSecurityTests.cs`: Testes unitários de fail-closed secret e anti-path traversal.
- `FEATURES.md`: Registro da documentação.

---

## Otimização de Resposta do Teste de Credenciais e Resolução Resiliente de Filas SQS no Scrape

Otimiza o endpoint `/test-auth` para responder em tempo recorde (~10-15s), eliminando travamentos de 3 a 5 minutos na interface, e implementa fallback resiliente e resolução segura de URLs de filas SQS entre desenvolvimento e produção tanto no Docker Compose quanto na API .NET.

### Comportamento e Regras
- **Otimização do Teste de Credenciais (`/test-auth`)**:
  - Removido o probing síncrono e exaustivo de data de início (`probeStartDate`) durante o teste de credenciais. Anteriormente, o endpoint disparava até 30 consultas PowerBI históricas sequenciais, monopolizando o processo Node, gerando rate limit 429 e congelando a UI com a mensagem "Testando credenciais...".
  - O teste agora apenas valida a autenticidade das credenciais no portal AVA PRO e captura o token/template, retornando em ~10-12 segundos com o status preciso (`ok` ou `wrong-password`).
  - O client .NET (`PbiScraperClient.TestAuthAsync`) foi encapsulado com um `CancellationTokenSource(TimeSpan.FromSeconds(45))` e tratamento explícito de exceções de rede e timeout, garantindo que o modal da interface nunca fique preso indefinidamente.
- **Resolução Resiliente de Filas SQS no Docker e Backend**:
  - `ScrapeOrchestrator` e `SqsResultBackgroundConsumerService` agora utilizam a função pura `FirstNonWhiteSpace` para inspecionar ordenadamente as variáveis de ambiente e de configuração (`AWS:SqsJobsQueueUrl`, `SQS_JOBS_QUEUE_URL`, `AWS__SqsJobsQueueUrl`, `AWS:SqsResultsQueueUrl`, etc.).
  - Caso valores em branco venham declarados no Docker Compose (`""`), o sistema não os considera como valor final válido e recorre automaticamente à fila dev/prod padrão apropriada, eliminando o erro `"Fila SQS de jobs não configurada ou serviço SQS indisponível para execução remota no Fargate"`.
  - As variáveis `SQS_JOBS_QUEUE_URL`, `SQS_RESULTS_QUEUE_URL`, `AWS_ECS_TASK_DEFINITION` e os mapeamentos de porta foram devidamente normalizados no `.env` e `docker-compose.yml`.

### Arquivos Modificados
- `pbi-scraper/server.js`: Remoção de `probeStartDate` no endpoint `/test-auth`.
- `SalesApp.Api/Services/PbiScraperClient.cs`: Timeout de 45s e tratamento explícito de exceção com retorno amigável.
- `SalesApp.Api/Services/ScrapeOrchestrator.cs`: Implementação de `FirstNonWhiteSpace` e fallback dev/prod seguro.
- `SalesApp.Api/Services/SqsResultBackgroundConsumerService.cs`: Implementação de `FirstNonWhiteSpace` e fallback dev/prod seguro.
- `docker-compose.yml`: Normalização das variáveis de ambiente SQS e ECS Task Definition para o container `salesapp-api`.
- `.env`: Configuração explícita das filas dev `dev-hdev-sales-scrape-jobs` e `dev-hdev-sales-dash`.

---

## Retentativa Inteligente contra Rate Limit (HTTP 429), Preservação de Dados e Resumo por Checkpoint no PowerBI Extractor

Adiciona proteção robusta contra erros de rate limit (`HTTP 429 - Too Many Requests`) durante a paginação do relatório do Consultor, retentativa automática com esperas graduais (1 min, 2 min, 5 min, 10 min), cadência preventiva entre páginas, preservação automática de dados parciais já minerados e salvamento/retomada de estado via checkpoints transacionais.

### Comportamento e Regras
- **Retentativa com Backoff Exponencial para HTTP 429**:
  - Ao receber status `HTTP 429` do PowerBI, a extração não falha imediatamente. O extrator executa até 4 tentativas com intervalos progressivos:
    - 1ª tentativa: pausa de 1 minuto (60s)
    - 2ª tentativa: pausa de 2 minutos (120s)
    - 3ª tentativa: pausa de 5 minutos (300s)
    - 4ª tentativa: pausa de 10 minutos (600s)
  - Respeita o cabeçalho `Retry-After` caso o servidor retorne um tempo superior.
  - Registra passos visuais detalhados na interface (`[PowerBI ⚠️ Rate Limit]` e `[PowerBI ✅ Recuperado]`).
- **Cadência Preventiva entre Páginas**:
  - O intervalo de descanso entre páginas sucessivas foi aumentado de 200ms para 1000ms (1 segundo), prevenindo o acionamento do limitador de requisições da Ademicon/PowerBI.
- **Preservação Automática de Dados Parciais**:
  - Se mesmo após os 4 retries o rate limit persistir na página N, todos os contratos obtidos com sucesso até a página N-1 (ex: 3.499 registros) são salvos em CSV, enviados ao bucket S3 e importados normalmente no banco com status `PartialSuccess` e aviso explicativo.
- **Gerenciamento de Checkpoints e Resumo**:
  - O módulo `pbi-scraper/checkpointManager.js` persiste em disco o estado transacional a cada página concluída (`pageCount`, `restartTokens`, `paginationContext`, `targetMonths`, `allRows`).
  - Ao reiniciar um scrape para a mesma matrícula e meses, o extrator detecta o checkpoint existente e retoma a paginação exatamente do `restartTokens` da página seguinte, sem reprocessar as páginas anteriores.
  - Ao concluir a extração de 100% dos dados, o checkpoint é automaticamente limpo.
- **Heartbeat de Visibilidade SQS**:
  - No `pbi-scraper/worker.js`, um temporizador de *heartbeat* renova a visibilidade da mensagem (`ChangeMessageVisibilityCommand` com 900s) a cada 2 minutos, impedindo que o SQS redistribua o trabalho durante as pausas de rate limit.

### Arquivos Modificados
- `pbi-scraper/extractorConsultor.js`: Implementação do loop resiliente a 429 com retentativas, pausas progressivas, intervalo preventivo de 1s e salvamento de dados parciais.
- `pbi-scraper/checkpointManager.js`: Módulo de persistência, validação e limpeza de checkpoints transacionais.
- `pbi-scraper/scrape.js`: Suporte e propagação do status `PartialSuccess` e avisos de extração parcial.
- `pbi-scraper/worker.js`: Adição do heartbeat SQS (`extendMessageVisibility`), upload de CSVs parciais e remoção da fila de jobs em `PartialSuccess`.
- `pbi-scraper/test-rate-limit-and-checkpoint.js`: Testes unitários do checkpoint manager e cálculo de backoff.
- `FEATURES.md`: Registro da documentação.

---

## Segregação de Ambientes AWS (Dev/Prod) no PowerBI Extractor & Correção de Autenticação Remota

Garante a segregação estrita entre os ambientes de **Desenvolvimento** e **Produção** para o PowerBI Extractor na AWS (ECS Fargate + SQS + Lambda Launcher), corrige o fluxo de "Validar Autenticação" em modo remoto/produção e assegura a interrupção imediata e exibição precisa de erros de autenticação (sem timeout espúrio).

### Comportamento e Regras
- **Segregação Estrita de Filas SQS e Configurações**:
  - **Produção**: Fila de entrada de jobs `hdev-sales-scrape-jobs`, fila de resultados `hdev-sales-dash`, bucket S3 `hdev-sales-dash` com prefixo `scrape-results/`, task definition ECS `pbi-scraper-worker`.
  - **Desenvolvimento**: Fila de entrada de jobs `dev-hdev-sales-scrape-jobs`, fila de resultados `dev-hdev-sales-dash`, bucket S3 `hdev-sales-dash` com prefixo `dev-scrape-results/`, task definition ECS `pbi-scraper-worker-dev`.
  - Configuração explícita de `AWS:SqsJobsQueueUrl` e `AWS:SqsResultsQueueUrl` no `appsettings.json` e `appsettings.Development.json`, eliminando sobreposição da fila de jobs com a de resultados.
- **Nova Chave de Criptografia e Task Definition Fargate para Dev**:
  - Registro da Task Definition `pbi-scraper-worker-dev:1` no cluster ECS `pbi-scraper-cluster` com uma nova chave criptográfica AES-256 (64 hex chars).
  - Lambda launcher (`pbi-scraper-launcher`) atualizada para receber dinamicamente `body.taskDefinition`, disparando instâncias de desenvolvimento ou produção conforme o ambiente originador da API.
- **Validação de Credenciais ("Validar autenticação") no Modo Fargate**:
  - Inclusão do container leve `pbi-scraper` no `docker-compose.prod.yml` escutando na rede interna Docker (`http://pbi-scraper:3001`).
  - Chamadas de teste de credenciais (`POST /test-auth`) são atendidas instantaneamente em 5–10 segundos pela VPS sem necessidade de aguardar cold start de tarefas no ECS Fargate.
- **Interrupção Imediata e Proteção contra Timeout Falso**:
  - No `pbi-scraper/worker.js`, falhas em `resolveCredentials` publicam na fila de resultados imediatamente com `authStatus: 'wrong-password'`, `loginSuccess: false`, `powerbiLoaded: false` e `completedAt`.
  - O disjuntor de segurança aborta o processamento da conta/lote de imediato ao detectar erro de login.
  - No `ScrapeDynamoLogService.MapToEntry`, qualquer registro com `AuthStatus == "wrong-password"` é imediatamente computado como `Failed` com a mensagem descritiva de credencial/senha, sem que o leitor de timeout dinâmico sobreponha a mensagem com "Tempo limite excedido (Timeout)".
  - No `DeduplicateJobs`, o status `wrong-password` tem precedência absoluta sobre timeouts legados de itens `Pending`.
  - No `SqsResultBackgroundConsumerService.cs`, mensagens sem `status` e sem `s3Key` são descartadas com log de aviso, impedindo que payloads brutos de jobs sejam interpretados como falhas de autenticação.

### Arquivos Modificados
- `SalesApp.Api/appsettings.json`: Adição de `SqsJobsQueueUrl`, `SqsResultsQueueUrl` e `EcsTaskDefinition`.
- `SalesApp.Api/appsettings.Development.json`: Adição de `EcsTaskDefinition` (`pbi-scraper-worker-dev`).
- `docker-compose.prod.yml`: Adição do container `pbi-scraper` para atendimento ao endpoint `/test-auth`.
- `pbi-scraper/worker.js`: Inclusão dos campos completos de falha de autenticação no bloco catch de credenciais.
- `SalesApp.Api/Services/ScrapeOrchestrator.cs`: Envio dinâmico de `taskDefinition` na chamada à Lambda launcher.
- `SalesApp.Api/Services/ScrapeDynamoLogService.cs`: Proteção contra substituição de erro de senha por timeout no `MapToEntry` e consolidação no `DeduplicateJobs`.
- `SalesApp.Api/Services/SqsResultBackgroundConsumerService.cs`: Descarte seguro de mensagens de fila sem status/s3Key.
- `infra/lambda/scraper-launcher/index.js`: Suporte a `body.taskDefinition`.
- `infra/task-definition.dev.json`: Criação da definição da task de desenvolvimento.
- `SalesApp.Tests/Services/ScrapeSchedulerAndTimeoutTests.cs`: Teste unitário garantindo proteção contra overwrite de timeout.
- `FEATURES.md`: Registro da documentação.

---

## Atualização das Regras do Plano de Carreira (Alef a Guimel) para Contratos Comercializados

Configuração dos níveis **Alef**, **Beth** e **Guimel** do plano de carreira para utilizarem a métrica `Contratos Comercializados` (`commercializedContracts`) com carência mínima de idade de 2 meses (`minAgeMonths: 2`), substituindo a antiga regra de `Prod. Ativa 12m (≥ 2 pagas)`.

### Comportamento e Regras
- **Requisitos de Promoção (Alef, Beth e Guimel)**:
  - O requisito de volume de vendas avalia agora `Contratos Comercializados ≥ Meta` (`commercializedContracts`, janela de 12 meses fechados, `minAgeMonths: 2`).
  - O requisito de retenção permanece `Retenção Estrita (15 meses)` (`strictRetention`, janela de 15 meses).
- **Consultores Sem Classificação**:
  - Usuários sem classificação ativa têm como meta o primeiro degrau da esteira (**Alef**). Dessa forma, são avaliados automaticamente pelos requisitos de **Alef**, exigindo a métrica `Contratos Comercializados` para a primeira promoção.
  - Na página `Performance do Consultor`, consultores sem classificação já têm a barra de progresso calculada sobre `commercializedContracts12mMinAge2` em direção à meta de Alef.
- **Snapshot de Performance dos Consultores**:
  - Na página `Performance do Consultor`, o cálculo de percentual de atingimento da meta de produção (`ProductionProgressPct`) e o valor exibido passam a utilizar a produção de contratos comercializados (`commercializedContracts12mMinAge2`).
- **Destaque Visual no Frontend**:
  - O card de métrica consolidada "Contratos Comercializados" recebe o badge e destaque "Requisito" na tela `Meu Plano de Carreira`.

### Arquivos Modificados
- `SalesApp.Api/CareerPlan/career-plan.json`: Atualização dos nós de requisitos de Alef, Beth e Guimel de `activeProduction` para `commercializedContracts` com `minAgeMonths: 2`.
- `SalesApp.Api/Services/CareerPlanService.cs`: Atualização do snapshot de consultores para considerar `eval.RawMetrics.CommercializedContracts12mMinAge2`.
- `SalesApp.IntegrationTests/CareerPlan/CareerPlanControllerTests.cs`: Atualização dos testes de integração para validar a nova métrica de promoção.
- `client/e2e-test/e2e/my_career_plan.spec.ts`: Atualização do teste E2E validando a indicação de requisito no card `commercializedContracts12mMinAge2`.
- `FEATURES.md`: Registro da alteração.

---

## Métrica Consolidada: Contratos Comercializados

Adiciona a métrica consolidada `Contratos Comercializados` ao Plano de Carreira (Meu Plano de Carreira e Performance do Consultor), permitindo visualizar o volume financeiro total comercializado no período de 12 meses fechados, considerando contratos elegíveis a partir do segundo mês de vida.

### Comportamento e Regras
- **Status Elegíveis**:
  - `Ativo` (`Active`)
  - `Atrasado 1` (`Late1`)
  - `Atrasado 2` (`Late2`)
  - `Atrasado 3` (`Late3`)
  - `Cancelado` (`Defaulted`)
- **Status Excluídos**:
  - `Desistente` (`Withdrawn`)
  - `Aguardando Pagamento` (`AwaitingPayment`)
  - `Transferido` (`Transferred`)
- **Regra de Janela e Carência**:
  - Considera os últimos 12 meses fechados em relação à data de referência (`windowMonths = 12`).
  - Carência mínima de idade: descarta os 2 primeiros meses de vida do contrato (`minAgeMonths = 2`, ou seja, `age >= 2`).
- **Valor e Exibição**:
  - Soma o valor financeiro dos contratos (`TotalAmount`), formatado em moeda brasileira (`R$`).
  - Exibido no card "Métricas Consolidadas do Usuário" em `Meu Plano de Carreira` e `Performance do Consultor`.

### Arquivos Modificados
- `SalesApp.Api/CareerPlan/CareerPlanConfig.cs`: Adição de `MetricKind.CommercializedContracts`.
- `SalesApp.Api/CareerPlan/CareerMetricsCalculator.cs`: Implementação de `ComputeCommercializedProduction` e cálculo de `CommercializedContracts12mMinAge2`.
- `SalesApp.Api/DTOs/CareerPlanDTOs.cs`: Inclusão de `CommercializedContracts12mMinAge2` no `CareerRawMetricsDto`.
- `SalesApp.Api/Services/CareerPlanService.cs`: Mapeamento de `CommercializedContracts12mMinAge2`.
- `SalesApp.Api/CareerPlan/CareerPlanConfigParser.cs`: Adição de aliases para `CommercializedContracts`.
- `SalesApp.Api/CareerPlan/CareerRuleEvaluator.cs`: Formatação de label e valor monetário.
- `SalesApp.Api/CareerPlan/CareerRawMetricKey.cs`: Mapeamento de chave para o frontend (`commercializedContracts12mMinAge2`).
- `SalesApp.Api/CareerPlan/CareerPlanConfigValidator.cs`: Validação de métrica com janela.
- `client/sales-dash/src/services/careerPlanService.ts`: Tipagem no DTO frontend.
- `client/sales-dash/src/components/careerPlanMetrics.ts`: Configuração visual do card de métrica.
- `SalesApp.IntegrationTests/CareerPlan/CareerPlanControllerTests.cs`: Teste de integração para validação de regras de status, carência e janela.
- `FEATURES.md`: Registro da funcionalidade.

---

## Remoção da Primeira Letra Vermelha em Títulos de Páginas e Modais

Remoção da estilização CSS via pseudo-elemento `::first-letter` com a cor vermelha (`#b2342b`), unificando a tipografia e cores dos títulos de páginas e caixas de diálogo modais em toda a aplicação.

### Comportamento e Regras
- **Páginas do Sistema**: Removido o seletor `.mantine-Title-root:not(.mantine-Modal-title)::first-letter` em `App.css`, que coloria a letra inicial de todos os componentes `<Title>` de vermelho. Os títulos agora renderizam uniformemente na cor do texto herdada do tema.
- **Modais Padrão (`StandardModal`)**: Removida a regra `.modal-header h2::first-letter` em `StandardModal.css`, assegurando que o título do modal tenha cor homogênea `#111827`.
- **Modais de Perguntas / QA (`SurveyModal`)**: Removida a regra `.survey-modal-header::first-letter` em `SurveyModal.css`, assegurando que o cabeçalho do formulário de pesquisa/QA tenha cor homogênea `#1c1c1e`.

### Arquivos Modificados
- `client/sales-dash/src/App.css`: Remoção do estilo `::first-letter` em `.mantine-Title-root`.
- `client/sales-dash/src/shared/StandardModal.css`: Remoção de `.modal-header h2::first-letter`.
- `client/sales-dash/src/components/Survey/SurveyModal.css`: Remoção de `.survey-modal-header::first-letter`.
- `FEATURES.md`: Registro da alteração.

---

## Desacoplamento de Filas SQS e Tabela DynamoDB para Scrape de PBI em Desenvolvimento

Desacoplamento completo do pipeline de scraping do PowerBI entre produção e desenvolvimento local, isolando filas SQS (Jobs e Resultados) e a tabela DynamoDB de logs de execução, evitando poluição e concorrência com o ambiente produtivo.

### Comportamento e Regras
- **Filas SQS Dedicadas para Desenvolvimento (AWS `us-east-1`)**:
  - `dev-hdev-sales-scrape-jobs`: Fila de entrada de jobs de scraping em modo remoto/assíncrono (`VisibilityTimeout = 900s`, retenção de 4 dias, criptografia SSE).
  - `dev-hdev-sales-dash`: Fila de saída/resultados consumida pelo backend para auto-importação (`VisibilityTimeout = 30s`, retenção de 4 dias, criptografia SSE).
- **Tabela DynamoDB Dedicada (`dev-pbi_scrape_logs`)**:
  - Criada na AWS (`us-east-1`) em modo sob demanda (`PAY_PER_REQUEST`).
  - Schema espelhado de produção: Chave primária `PK` (String, HASH) e `SK` (String, RANGE) e índice secundário global `GSI1` (`GSI1PK` HASH, `GSI1SK` RANGE, projeção `ALL`).
  - Habilitado Time to Live (TTL) nativo no atributo `TTL`.
  - Tabela iniciada totalmente vazia para isolamento de testes locais.
- **Permissões IAM**:
  - Adicionada a política inline `SalesAppDevPbiScrapeLogsPolicy` ao usuário AWS `salesApp`, autorizando operações na nova tabela `dev-pbi_scrape_logs` e em seus índices.
- **Configuração de Ambiente**:
  - `SalesApp.Api/appsettings.Development.json` configurado com `DynamoDbTable`, `SqsQueueUrl`, `SqsResultsQueueUrl` e `SqsJobsQueueUrl` apontando para os recursos de desenvolvimento.
  - O arquivo `.env` foi limpo de nomes de tabelas e URLs de filas, reservando-o exclusivamente a credenciais sensíveis.
  - O ambiente de produção permanece inalterado lendo os recursos produtivos padrão de `appsettings.json`.

### Arquivos Modificados
- `SalesApp.Api/appsettings.Development.json`: Configuração de `DynamoDbTable`, `SqsQueueUrl`, `SqsResultsQueueUrl` e `SqsJobsQueueUrl` com os recursos de dev.
- `.env`: Remoção de `AWS_DYNAMODB_TABLE`, `SQS_RESULTS_QUEUE_URL` e `SQS_JOBS_QUEUE_URL`.
- `SalesApp.Tests/ConfigurationHierarchyTests.cs`: Adicionado teste `ConfigureAppConfigurationHierarchy_WhenDevelopment_OverridesPbiScrapeSettingsFromDevelopmentJson`.
- `FEATURES.md`: Registro da funcionalidade.

---

## Detecção e Exibição Imediata de Senha Errada / Expirada no PowerBI Extractor e Notificação Assíncrona via SQS

Correção do ciclo de tratamento de erros de autenticação no PowerBI Extractor, garantindo que falhas de login (senha incorreta, senha expirada ou credenciais inválidas) no AVA PRO sejam registradas e exibidas imediatamente como "Senha Incorreta / Senha Expirada" nos logs e detalhes da execução (`/scrapes/runs/:runId`), eliminando a exibição espúria de "Tempo limite excedido (Timeout)" e travando a conta contra novos disparos até alteração explícita de senha.

### Comportamento e Regras
- **Detecção Abrangente no Scraper (`auth.js` e `scrape.js`)**:
  - `detectLoginErrorText` expandido para reconhecer variações de senha expirada (`"sua senha expirou"`, `"senha vencida"`, `"trocar senha"`, `"redefinir senha"`, `"redefinição de senha"`, `"senha temporária"`) e credenciais inválidas (`"usuário inválido"`, `"não autorizado"`, `"acesso negado"`).
  - Verificação de redirecionamentos de URL pós-login para telas de alteração forçada de credencial (`/redefinir`, `/trocar-senha`, `/alterar-senha`, `/primeiro-acesso`), levantando imediatamente `AuthError('wrong-password')` sem aguardar timeout de carregamento do dashboard/PowerBI iframe.
  - Em `scrape.js`, qualquer falha durante a autenticação propaga deterministicamente `status = 'Failed'`, `authStatus = 'wrong-password'`, `loginSuccess = false`, `powerbiLoaded = false` e a mensagem descritiva do erro.
- **Notificação de Falhas pelo Worker SQS (`worker.js`)**:
  - O worker publica na fila `SQS_RESULTS_QUEUE_URL` tanto em caso de sucesso (`Succeeded`) quanto em caso de falha (`Failed`) ou disparo do disjuntor de segurança de lote/conta.
  - O payload inclui `status: 'Failed'`, `authStatus: 'wrong-password'`, `authMessage`, `error` e `authSteps`, evitando que jobs com falha fiquem órfãos como `Running` no DynamoDB.
- **Consumo e Bloqueio de Credencial no Backend (`SqsResultBackgroundConsumerService.cs`)**:
  - O consumidor SQS trata mensagens de resultado com `status == "Failed"` (mesmo sem `s3Key`).
  - Atualiza imediatamente o status no DynamoDB via `IScrapeDynamoLogService.WriteJobStatusAsync` com `Status: "Failed"`, `AuthStatus: "wrong-password"` e a mensagem detalhada do erro.
  - Trava a conta no banco relacional (`ScrapeConfig.CredentialStatus = "wrong-password"`), bloqueando automaticamente novos disparos manuais e execuções agendadas pelo scheduler até que o usuário atualize a senha.
- **Mapeamento e Exibição Visual no Frontend (`ScrapeRunDetailPage.tsx`)**:
  - `getAuthStatusBadge` atualizado para mapear `'wrong-password'` (e fallback de erro de autenticação) para o badge preenchido vermelho `<Badge color="red" variant="filled">Senha Incorreta</Badge>`.
  - Exibe a mensagem de erro específica capturada na coluna "Observações / Passos", eliminando o falso timeout.

### Arquivos Modificados
- `pbi-scraper/auth.js`: Ampliação de `detectLoginErrorText`, inspeção de URLs de troca de senha e fallback determinístico de falha de login.
- `pbi-scraper/captureTemplate.js`: Inspeção de URLs de troca de senha e tratamento alinhado com `auth.js`.
- `pbi-scraper/scrape.js`: Tratamento unificado de erros de autenticação garantindo `authStatus = 'wrong-password'` e `loginSuccess = false`.
- `pbi-scraper/worker.js`: Publicação obrigatória de resultados de jobs com falha e abortos pelo disjuntor na fila `SQS_RESULTS_QUEUE_URL`.
- `pbi-scraper/test-auth-errors.js`: Testes unitários para as novas variações de detecção de senha expirada e credenciais inválidas.
- `SalesApp.Api/Services/SqsResultBackgroundConsumerService.cs`: Processamento de resultados de falha via SQS, atualização no DynamoDB e trava de segurança (`CredentialStatus = "wrong-password"`).
- `SalesApp.Tests/Services/ScrapeSchedulerAndTimeoutTests.cs`: Teste unitário para mapeamento de status de autenticação `wrong-password` no log.
- `client/sales-dash/src/components/Scrape/ScrapeRunDetailPage.tsx`: Mapeamento do badge `Senha Incorreta` para `wrong-password`.
- `FEATURES.md`: Documentação da funcionalidade.

---

## Normalização Contínua de Grupos em Importações (PowerBI Scraper e Dashboard)

Normalização obrigatória de nomes de grupos (remoção de zeros à esquerda com `NormalizationUtils.NormalizeNumber`) em todas as etapas de ingestão de dados de contratos (PowerBI Scraper, Wizard e Dashboard de Contratos), garantindo que novos contratos e contratos existentes fiquem associados exclusivamente a grupos normalizados e canônicos.

### Comportamento e Regras
- **Normalização no Ponto de Entrada (Scraper e Wizard)**:
  - Nos controladores e serviços de upload (`ImportsController.UploadFileInternal` e `WizardService.Step1Upload`), as cotas compostas (formato `grupo;cota;versao;cliente;contrato`) têm a primeira parte explicitamente normalizada com `NormalizationUtils.NormalizeNumber` antes de popular a chave virtual `cota.group`.
- **Validação e Resolução de Grupos (`ImportValidationService` e `ImportExecutionService`)**:
  - `ImportValidationService.ValidateContractRowAsync`: Normaliza a chave `GroupId` informada no arquivo antes de verificar a existência no banco (`_context.Groups.AnyAsync`), prevenindo erros falsos de validação quando o grupo já existe com nome normalizado.
  - `ImportExecutionService.BuildContractFromRowAsync` e `BuildContractDashboardFromRowAsync`: Normalizam o valor de grupo (`groupValue = NormalizationUtils.NormalizeNumber(groupValue)`) antes de chamar `ResolveGroupIdAsync` com criação automática (se habilitada) ou busca estrita por nome.
- **Atualização Incondicional de Grupo em Contratos Existentes**:
  - Em `BuildContractDashboardFromRowAsync`, quando um contrato existente é reimportado via Dashboard ou PowerBI Scraper, o campo `contract.GroupId` é sempre atualizado para o grupo normalizado resolvido (`if (groupId.HasValue) contract.GroupId = groupId;`), garantindo que qualquer contrato que estivesse previamente apontando para um grupo incorreto ou desatualizado seja corrigido automaticamente na reimportação.
- **Isolamento de Atribuição de Segmento**:
  - O preenchimento do campo `Segment` em grupos continua estritamente manual ou via importação dedicada de planilha de grupos (`GroupImportModal`), nunca sendo inferido ou sobregravado durante a importação de contratos do PowerBI.

### Arquivos Modificados / Adicionados
- `SalesApp.Api/Controllers/ImportsController.cs`: Normalização de `cota.group` ao decompor string de cota.
- `SalesApp.Api/Services/WizardService.cs`: Normalização de `cota.group` no upload do wizard.
- `SalesApp.Api/Services/ImportValidationService.cs`: Normalização de grupo na validação de linhas.
- `SalesApp.Api/Services/ImportExecutionService.cs`: Normalização de `groupValue` na criação e atualização mandatória de `GroupId` para contratos existentes no dashboard.
- `SalesApp.IntegrationTests/Imports/DashboardGroupNormalizationImportTests.cs`: Teste de integração validando a normalização de grupos com zeros (`000560` -> `560`) e a atualização automática do `GroupId` em contratos reimportados com novos grupos (`000720` -> `720`).
- `FEATURES.md`: Registro da documentação da funcionalidade.

---

## Normalização de Nomes de Grupos (Zeros à Esquerda), Deduplicação e Migração de Contratos

Migração de banco de dados do Entity Framework Core (`20261108080000_NormalizeGroupNamesAndDeduplicate.cs`) para normalizar nomes de grupos no SQLite, consolidando registros duplicados causados por zeros à esquerda históricos (ex: `000560` vs `560`), migrando contratos vinculados e preservando dados de segmentos.

### Comportamento e Regras
- **Identificação e Mapeamento Canônico**:
  - Para cada grupo, o nome normalizado é calculado removendo zeros à esquerda (`CASE WHEN LTRIM(Name, '0') = '' THEN '0' ELSE LTRIM(Name, '0') END`).
  - Quando já existe o grupo com o nome normalizado (ex: `560`), ele é selecionado como canônico.
  - Quando existem apenas variantes com zeros (ex: `000888` e `0888`), a variante com menor `Id` é definida como canônica para posterior renomeação.
- **Herança e Preservação de Segmento**:
  - Se o grupo canônico estiver com o campo `Segment` nulo e qualquer duplicata possuir segmento atribuído, o valor é migrado para o grupo canônico.
- **Migração Transacional de Contratos**:
  - Todos os contratos vinculados a duplicatas (`GroupId` apontando para o grupo com zeros) são migrados para o `CanonicalGroupId`.
- **Exclusão de Duplicatas e Renomeação In-Place**:
  - Grupos duplicados com zeros são excluídos permanentemente da tabela `Groups`.
  - Grupos canônicos remanescentes que possuíam zeros no nome são renomeados in-place para seu nome normalizado.
- **Prevenção Contínua**:
  - `ImportExecutionService.cs` ajustado para busca estrita pelo nome normalizado (`NormalizationUtils.NormalizeNumber`), eliminando o fallback incorreto de busca por chave primária surrogate `Id`.

### Arquivos Adicionados / Modificados
- `SalesApp.Api/Migrations/20261108080000_NormalizeGroupNamesAndDeduplicate.cs`: Migração SQL transacional de consolidação, migração de contratos e remoção de duplicatas.
- `SalesApp.Api/Migrations/20261108080000_NormalizeGroupNamesAndDeduplicate.Designer.cs`: Metadados da migração.
- `SalesApp.Api/Services/ImportExecutionService.cs`: Correção da resolução de grupos para casamento estrito por nome normalizado e proteção contra `NullReferenceException` em matrículas.
- `SalesApp.IntegrationTests/Groups/GroupNormalizationMigrationTests.cs`: Teste de integração validando migração de contratos, exclusão de grupos duplicados e herança de segmento.
- `FEATURES.md`: Registro da funcionalidade.

---

## Importação de Grupos via Planilha Excel (`.xlsx`) com Upsert Automático

Adição de funcionalidade de importação em lote de grupos a partir de arquivos `.xlsx` com colunas flexíveis de Grupo e Segmento, realizando criação de novos grupos e atualização (*upsert*) de grupos existentes.

### Comportamento e Regras
- **Botão e Modal de Importação (`GroupImportModal.tsx`)**:
  - Disponibilizado botão **"Importar"** com ícone `IconUpload` no cabeçalho da página de gerenciamento de grupos (`/#/groups`).
  - O modal permite selecionar e enviar arquivos `.xlsx` e dispõe do botão **"Baixar Modelo (.xlsx)"** para download do arquivo template de exemplo (`modelo_importacao_grupos.xlsx`).
- **Mapeamento Flexível de Colunas**:
  - Reconhecimento automático e flexível de cabeçalhos no Excel sem distinção de maiúsculas/minúsculas ou acentos:
    - Coluna de Grupo: `grupo`, `groupo`, `nome`, `group`, `name`.
    - Coluna de Segmento: `segmento`, `segment`, `seguimento`.
- **Parsing e Validação de Segmentos**:
  - Valores textuais aceitos:
    - `"Lar"` / `"1"` $\rightarrow$ Segmento 1 (`Lar`)
    - `"Motores"` / `"Motor"` / `"2"` $\rightarrow$ Segmento 2 (`Motores`)
    - `"Serviços"` / `"Servicos"` / `"3"` $\rightarrow$ Segmento 3 (`Serviços`)
    - Vazio ou em branco $\rightarrow$ `null`
  - Valores incompatíveis geram erro específico na linha sem interromper o processamento das demais linhas.
- **Regras de Upsert de Grupos**:
  - Identificação de grupos pelo nome normalizado (`NormalizationUtils.NormalizeNumber`).
  - **Grupo Existente**: Atualiza o campo `Segment`, reativa o registro caso estivesse desativado (`IsActive = true`) e preserva campos preexistentes (`Commission`, `Description`).
  - **Novo Grupo**: Cria o grupo ativo (`IsActive = true`) com o segmento informado, comissão inicial em 0% e descrição vazia.
- **Relatório e Feedback**:
  - O modal exibe contadores de grupos criados, atualizados e com erro, além da lista discriminada das linhas com falha de validação.

### Arquivos Adicionados / Modificados
- `SalesApp.Api/DTOs/GroupImportResponse.cs`: DTOs de resposta da importação e detalhamento de erros de linha.
- `SalesApp.Api/Models/Segment.cs`: Método de extensão `TryParseSegment` para conversão determinística e tolerante a acentos e formatos numéricos/textuais.
- `SalesApp.Api/Controllers/GroupsController.cs`: Endpoints `POST /api/groups/import` e `GET /api/groups/import/template`.
- `SalesApp.IntegrationTests/Groups/GroupsControllerIntegrationTests.cs`: Testes de integração para importação com upsert, reativação, segmento nulo, erros e download do template.
- `client/sales-dash/src/services/contractService.ts`: Tipos `GroupImportResult` e funções `importGroups` e `downloadGroupImportTemplate`.
- `client/sales-dash/src/components/GroupImportModal.tsx`: Modal com upload de `.xlsx`, download de template e resumo de resultados.
- `client/sales-dash/src/components/GroupsPage.tsx`: Botão "Importar" no cabeçalho e integração do modal.
- `client/sales-dash/src/components/GroupImportModal.test.tsx`: Testes unitários do modal de importação.
- `client/sales-dash/src/components/GroupsPage.test.tsx`: Teste de abertura do modal de importação.
- `client/sales-dash/src/services/contractService.test.ts`: Testes unitários para envio de `FormData` e download de template.
- `FEATURES.md`: Registro da funcionalidade.

---

## Padronização Visual e Ordenação da Tela de Grupos (`/#/groups`)

Ajuste do layout da página de gerenciamento de grupos para total conformidade com o design system do Mantine UI v7 e o AppShell do SalesApp, com ordenação prioritária e destaque visual para grupos sem segmento definido.

### Comportamento e Regras
- **Integração Completa ao AppShell**:
  - A página agora encapsula seu conteúdo como filho de `<Menu>{children}</Menu>`, posicionando a interface corretamente dentro de `AppShell.Main` sobre fundo padronizado `#f5f5f5` e eliminando anomalias de layout e espaçamento vazio.
- **Card e Tabela Padronizados (`GroupsPage.css`)**:
  - A tabela de grupos é renderizada em um cartão branco estilizado (`.groups-table-container`), consistente com as telas de *Equipes*, *Matrículas* e *Lojas*.
  - Cabeçalho padronizado com `Title order={2} size="h2"`, contador de grupos por status e botões de ação Mantine.
- **Ordenação por Segmento com Nulos no Topo**:
  - Grupos cujo segmento não está definido (`segment == null`) são ordenados prioritariamente no topo da listagem para rápida identificação e manutenção.
  - Grupos com segmento atribuído seguem em ordem numérica crescente (`1: Lar`, `2: Motores`, `3: Serviços`).
  - Como critério secundário de desempate, os grupos são ordenados alfanumericamente pelo nome (`localeCompare(..., 'pt-BR', { numeric: true })`).
- **Destaque Visual para Grupos sem Segmento**:
  - As linhas da tabela correspondentes a grupos sem segmento recebem preenchimento de fundo em tom vermelho suave (`#fef2f2`).
  - Na coluna "Segmento", exibe-se o badge informativo `<Badge color="red" variant="light" size="sm">Não Definido</Badge>`.
- **Modais com Alto Contraste**:
  - Títulos dos modais de cadastro, edição e confirmação de desativação configurados com cor primária de alto contraste (`#1c1c1e`) em elemento inline (`component="span"`), prevenindo textos invisíveis e avisos de aninhamento no DOM.

### Arquivos Adicionados / Modificados
- `client/sales-dash/src/components/GroupsPage.tsx`: Encapsulamento em `<Menu>`, ordenação por segmento e nome, destaque de linhas sem segmento, badges de status e títulos de modal de alto contraste.
- `client/sales-dash/src/components/GroupsPage.css`: Estilização responsiva do container, cartão da tabela e linha de destaque com fundo vermelho pastel.
- `client/sales-dash/src/components/GroupsPage.test.tsx`: Testes de renderização com mock de `Menu`, verificação de badge "Não Definido" e teste unitário da função de ordenação `sortGroupsBySegmentAndName`.
- `FEATURES.md`: Registro da funcionalidade.

---

## Desacoplamento da Tabela Helpdesk em Ambiente de Desenvolvimento (`dev-salesapp-helpdesk`)

Desacoplamento do banco de dados DynamoDB do Helpdesk entre os ambientes de produção e desenvolvimento, isolando os testes locais e evitando poluição ou concorrência na base de produção `salesapp-helpdesk`.

### Comportamento e Regras
- **Criação da Tabela Dedicada para Dev**:
  - Tabela DynamoDB `dev-salesapp-helpdesk` provisionada na AWS (`us-east-1`) em modo sob demanda (`PAY_PER_REQUEST`).
  - Espelhamento de schema da produção: Chave primária composta `PK` (String, HASH) e `SK` (String, RANGE), acompanhada do índice global secundário `GSI1` (`GSI1PK` HASH, `GSI1SK` RANGE, projeção `ALL`).
  - Tabela inicializada totalmente vazia para permitir testes locais limpos e isolados.
- **Hierarquia de Configuração Local**:
  - `SalesApp.Api/appsettings.Development.json` configurado com `"HelpdeskTable": "dev-salesapp-helpdesk"` dentro da seção `AWS`.
  - Em ambiente de produção (`appsettings.json`), a configuração padrão permanece `salesapp-helpdesk`.
  - O arquivo `.env` foi mantido livre de sobrescritas para essa tabela, preservando sua responsabilidade estrita para credenciais e segredos sensíveis.

### Arquivos Adicionados / Modificados
- `SalesApp.Api/appsettings.Development.json`: Adicionada a propriedade `"HelpdeskTable": "dev-salesapp-helpdesk"` na seção `"AWS"`.
- `SalesApp.Tests/ConfigurationHierarchyTests.cs`: Adicionado teste unitário `ConfigureAppConfigurationHierarchy_WhenDevelopment_OverridesHelpdeskTableFromDevelopmentJson` validando a resolução da tabela em ambiente de desenvolvimento.
- `FEATURES.md`: Registro da funcionalidade.

---

## Consolidação do Menu Lateral e Renomeação para "Performance do Consultor"

Simplificação da estrutura do menu lateral de navegação no módulo de Plano de Carreira para as roles `admin` e `superadmin`.

### Comportamento e Regras
- **Omissão de Rota Individual no Menu Lateral**:
  - A rota `/#/career-plan` deixa de ter uma entrada direta no menu lateral. Ela permanece ativa no roteamento como página de detalhes aprofundados para cada consultor, acessível via ação "Ver mais" na tabela de consultores ou navegação direta por link/URL com `?userId=...`.
- **Subitem Único no Grupo "Plano de Carreira"**:
  - O grupo expansível de menu **Plano de Carreira** para `admin` e `superadmin` agora contém um único item de navegação intitulado **Performance do Consultor**, direcionando para a rota `/#/career-plan/consultants`.
- **Renomeação da Tela de Consultores**:
  - A página `/#/career-plan/consultants` foi renomeada no cabeçalho de "Lista de consultores" para **Performance do Consultor**, unificando a nomenclatura e eliminando duplicidades visuais no menu.

### Arquivos Adicionados / Modificados
- `client/sales-dash/src/components/Menu.tsx`: Remoção do item `/#/career-plan` e renomeação do item `/#/career-plan/consultants` para "Performance do Consultor".
- `client/sales-dash/src/components/CareerPlanConsultantsPage.tsx`: Alteração do título da página para "Performance do Consultor".
- `client/e2e-test/e2e/my_career_plan.spec.ts`: Atualização do fluxo de navegação do admin pelo menu lateral.
- `client/e2e-test/e2e/career_plan_progression.spec.ts`: Atualização da validação do título do cabeçalho da página de consultores.
- `FEATURES.md`: Registro da funcionalidade.

---

## Padrão Ativo (Default On) para "Aguardando Pagamento" e "Incluir Usuários Desativados"

As preferências do usuário para visualização e retenção de contratos com pagamento pendente e exibição de usuários inativos nos filtros foram migradas para o estado padrão **ativo** (`true`) para todos os usuários do sistema.

### Comportamento e Regras
- **Ativação Padrão para Novos e Existentes Usuários**:
  - `TreatUnpaidActiveAsAwaitingPayment`: contratos com status `NORMAL` (ativo) que ainda não tiveram pagamento confirmado (`HasPayment == false`) são computados e exibidos como `Aguardando Pagamento` por padrão.
  - `IncludeInactiveUsersInFilter`: o seletor de usuários na tela de contratos (`/#/contracts`) e no formulário de contratos (`ContractForm`) passa a exibir por padrão todos os usuários (ativos e inativos), preservando o histórico de contratos de ex-membros de equipes.
  - Uma migração do Entity Framework Core atualizou todos os registros já existentes na tabela `Users` para terem ambos os campos em `1` (`true`).
  - Novos usuários criados na base herdam automaticamente `true` via default constraint no banco e no modelo `User.cs`.
- **Customização e Persistência**:
  - Usuários mantêm a autonomia de alternar manualmente as opções no modal de configurações da página de contratos (`/#/contracts`), persistindo a escolha individual via `PUT /api/users/me/preferences`.
  - O estado inicial do frontend (`useState(true)`) e os fallbacks da API inicializam como `true`, eliminando flickers na interface antes da resposta do servidor.

### Arquivos Adicionados / Modificados
- `SalesApp.Api/Models/User.cs`: Valor padrão alterado para `true` em `TreatUnpaidActiveAsAwaitingPayment` e `IncludeInactiveUsersInFilter`.
- `SalesApp.Api/Data/AppDbContext.cs`: Configuração de `HasDefaultValue(true)` para ambas as colunas.
- `SalesApp.Api/Controllers/ContractsController.cs`: Fallbacks de usuário nulo ajustados para `true`.
- `SalesApp.Api/Migrations/20261104103000_SetUserPreferencesDefaultTrueAndEnableForAllUsers.cs`: Migração de dados aplicando `UPDATE Users SET ... = 1` para todos os usuários existentes.
- `SalesApp.Api/Migrations/20261104103000_SetUserPreferencesDefaultTrueAndEnableForAllUsers.Designer.cs`: Metadados da migração.
- `SalesApp.Api/Migrations/AppDbContextModelSnapshot.cs`: Atualização do snapshot do EF Core.
- `SalesApp.Tests/UsersControllerTests.cs`: Testes unitários para modelo padrão e endpoints de preferências.
- `client/sales-dash/src/components/ContractsPage.tsx`: Estados padrão inicializados como `true`.
- `client/sales-dash/src/components/ContractForm.tsx`: Fallback de inativos ajustado para `true`.
- `FEATURES.md`: Registro da funcionalidade.

---

## RT1 Pago para Contratos Ativos de Idade 0 e Simulador de RT Atual no Plano de Carreira

Aprimoramentos no módulo de Plano de Carreira: exibição de RT1 como pago para contratos ativos recém-emitidos (idade 0 meses) na tabela de acompanhamento de contratos, e simulador interativo em tempo real de RT Atual para previsão de impacto na retenção e nos requisitos de promoção de carreira sem persistência de dados.

### Comportamento e Regras
- **RT1 Pago para Contratos Ativos de Idade 0**:
  - Na tabela visual de **Acompanhamento de Contratos (RT1 a RT6 e RT Atual)**, contratos com status `Ativo` (sem parcelas em atraso) que possuem 0 meses de idade (emitidos no mês corrente do fechamento) agora exibem a primeira parcela (`RT1`) preenchida como `Pago` (círculo verde).
  - Contratos com status de atraso ou inadimplência (`Late1`, `Late2`, `Late3`, `Defaulted`) ou cancelados continuam obedecendo às regras de apuração normais (exibindo em branco se idade 0).
  - Esta regra é estritamente de visualização na tabela de RTs e não altera cálculos de métricas de carreira (produção ativa, idades de carência de contrato ou retenção calculada).
- **Simulador Interativo de RT Atual ("Simulador")**:
  - Disponível nas visualizações de plano de carreira para `user` ("Meu Plano de Carreira"), `admin` e `superadmin` ("Plano de Carreira").
  - Botão **Simulador** no cabeçalho da tabela de RT: ao ser ativado, os círculos da coluna **RT ATUAL** tornam-se botões clicáveis com efeito visual pulsante (`rt-pulse` box-shadow animation) indicando que são interativos.
  - Ao clicar em uma célula de RT Atual, o status é alternado entre **Em dia (Verde)** e **Atrasado (Vermelho)**.
  - As linhas que sofreram alteração simulada recebem destaque visual com plano de fundo em tom suave de amarelo (`rt-row-modified`) e um selo `Simulado`.
  - A cada clique, o frontend aciona o endpoint correspondente (`POST /api/career-plan/me/simulate` para o próprio consultor ou `POST /api/career-plan/users/{userId}/simulate` para administradores) recalculando todas as métricas, cartões de nível e tabela de requisitos de promoção de carreira em memória.
  - A visão de avaliação exibe um alerta e selos informando que os valores apresentados são simulados.
  - Botão **Limpar simulação** reverte todas as modificações mantendo o simulador aberto.
  - Botão **Sair do simulador** desativa o simulador e restaura os dados reais.
  - **100% Stateless e Seguro**: Nenhuma alteração é gravada no banco de dados SQLite nem no DynamoDB. Administradores continuam estritamente restritos ao escopo de seus subordinados de 1º nível.

### Arquivos Adicionados / Modificados
- `SalesApp.Api/CareerPlan/ContractPaymentTracking.cs`
- `SalesApp.Api/CareerPlan/ContractSimulation.cs`
- `SalesApp.Api/DTOs/CareerPlanDTOs.cs`
- `SalesApp.Api/Services/ICareerPlanService.cs`
- `SalesApp.Api/Services/CareerPlanService.cs`
- `SalesApp.Api/Controllers/MyCareerPlanController.cs`
- `SalesApp.Api/Controllers/CareerPlanController.cs`
- `SalesApp.Tests/CareerPlan/ContractPaymentTrackingTests.cs`
- `SalesApp.IntegrationTests/CareerPlan/CareerPlanControllerTests.cs`
- `SalesApp.IntegrationTests/CareerPlan/MyCareerPlanControllerTests.cs`
- `client/sales-dash/src/services/careerPlanService.ts`
- `client/sales-dash/src/components/ContractRtTable.tsx`
- `client/sales-dash/src/components/CareerPlanEvaluationView.tsx`
- `client/sales-dash/src/components/MyCareerPlanPage.tsx`
- `client/sales-dash/src/components/CareerPlanPage.tsx`
- `client/sales-dash/src/components/CareerPlanPage.css`
- `client/e2e-test/e2e/career_plan_progression.spec.ts`

## Hierarquia de Resolução de Configurações em Cascata (E2E, Development, Produção e .env)

Estrutura de carregamento e resolução em 4 níveis hierárquicos para o backend `SalesApp.Api`, garantindo que ao executar em modo `E2E` as configurações herdem primeiramente as definições de desenvolvimento (ex: tabelas DynamoDB `dev-salesapp-data-cache`), com posterior sobreposição de regras de E2E e arquivos `.env` / variáveis de ambiente no topo de precedência.

### Comportamento e Regras
- **Hierarquia de 4 Níveis (níveis superiores sobrescrevem níveis inferiores)**:
  - **1º Nível (Base / Produção):** `appsettings.json` — fornece os padrões globais e de produção.
  - **2º Nível (Desenvolvimento):** `appsettings.Development.json` — carregado tanto quando `ASPNETCORE_ENVIRONMENT=Development` quanto quando `ASPNETCORE_ENVIRONMENT=E2E`. Isso garante que recursos como DynamoDB (`DataCacheTable = dev-salesapp-data-cache`) herdem os recursos de desenvolvimento durante os testes E2E em vez de apontar para produção.
  - **3º Nível (E2E específico):** `appsettings.E2E.json` — aplicado quando o ambiente for `E2E`, sobrescrevendo definições de desenvolvimento apenas no que for específico de teste automatizado (ex: banco SQLite `data/SalesApp.E2E.db`).
  - **4º Nível (Arquivos .env e Variáveis de Ambiente do Sistema)**:
    - **Arquivos `.env`:** Busca segura por `.env`, `.env.development`, `.env.e2e` ou `.env.local` tanto na pasta da API quanto na raiz da solução, mapeando chaves simples e compostas (`__` convertido para `:`).
    - **Variáveis de Ambiente do Sistema/Container:** `AddEnvironmentVariables()` no topo absoluto da cadeia de configuração, garantindo que variáveis injetadas via CLI, CI/CD ou Docker Compose tenham a última palavra.
- **Isolamento e Segurança**:
  - Implementado através da classe utilitária [ConfigurationHierarchy.cs](file:///Users/hudson/development/sales-dash/SalesApp.Api/Utils/ConfigurationHierarchy.cs), separando parsing puro (`ParseDotEnv`) de efeitos de borda (I/O de arquivos e injeção no `IConfigurationBuilder`).
  - Tratamento resiliente e tolerante a falhas na ausência de arquivos `.env` ou seções específicas.

### Arquivos Adicionados / Modificados
- `SalesApp.Api/Utils/ConfigurationHierarchy.cs`
- `SalesApp.Api/Program.cs`
- `SalesApp.Tests/ConfigurationHierarchyTests.cs`
- `FEATURES.md`

## Meu Plano de Carreira (Visão Pessoal para Roles User e Admin)

Item de menu de primeiro nível **Meu Plano de Carreira** (`#/my-career-plan`) visível exclusivamente para usuários com as roles `user` e `admin` (oculto para `superadmin`), permitindo que cada consultor visualize seu próprio plano de carreira de forma otimizada via cache no DynamoDB (`salesapp-data-cache` / `dev-salesapp-data-cache`), com recálculo sob demanda e lazy load do Acompanhamento de Contratos (RT1 a RT6).

### Comportamento e Regras
- **Acesso e Escopo Pessoal**:
  - Exibido apenas para roles `user` e `admin`. Não é exibido para `superadmin` (que possui acesso gerencial irrestrito à Performance do Consultor e Lista de Consultores).
  - O usuário autenticado visualiza unicamente o seu próprio plano de carreira. O identificador do usuário é extraído de forma estrita e segura da claim `NameIdentifier` do token JWT emitido.
- **Cache de Avaliação Completa no DynamoDB**:
  - Dados salvos na tabela genérica `salesapp-data-cache` (ou `dev-salesapp-data-cache` em desenvolvimento) com chave `PK = CAREER_EVALUATION#USER#{userId}` e `SK = LATEST`.
  - Atributo nativo `TTL` de 60 dias (2 meses).
  - Ao acessar a tela, se houver snapshot em cache válido, é servido instantaneamente. Se não houver (cache ausente/expirado ou níveis Guimel+), a API avalia sob demanda na hora, armazena no cache e retorna.
  - Botão **Atualizar** dispara recálculo forçado via `POST /api/career-plan/me/refresh`, atualizando o cache e exibindo os novos valores.
- **Lazy Load de Contratos RT1 a RT6**:
  - O bloco de **Acompanhamento de Contratos (RT1 a RT6 e RT Atual)** é renderizado automaticamente logo após o carregamento da avaliação, realizando sua própria chamada assíncrona ao endpoint `GET /api/career-plan/me/contracts-rt` com paginação independente.
- **Segurança e Isolamento**:
  - Endpoints dedicados em `MyCareerPlanController` (`/api/career-plan/me`), sem parâmetros de identificação arbitrária de usuário, garantindo isolamento total entre usuários.

### Arquivos Adicionados / Modificados
- `SalesApp.Api/CareerPlan/Repositories/ICareerPlanEvaluationCacheRepository.cs`
- `SalesApp.Api/CareerPlan/Repositories/DynamoDbCareerPlanEvaluationCacheRepository.cs`
- `SalesApp.Api/Controllers/MyCareerPlanController.cs`
- `SalesApp.Api/DTOs/CareerPlanDTOs.cs`
- `SalesApp.Api/Services/ICareerPlanService.cs`
- `SalesApp.Api/Services/CareerPlanService.cs`
- `SalesApp.Api/Startup.cs`
- `SalesApp.IntegrationTests/TestStartup.cs`
- `SalesApp.IntegrationTests/CareerPlan/MyCareerPlanControllerTests.cs`
- `client/sales-dash/src/services/careerPlanService.ts`
- `client/sales-dash/src/components/CareerPlanEvaluationView.tsx`
- `client/sales-dash/src/components/ContractRtTable.tsx`
- `client/sales-dash/src/components/MyCareerPlanPage.tsx`
- `client/sales-dash/src/components/CareerPlanPage.tsx`
- `client/sales-dash/src/components/Menu.tsx`
- `client/sales-dash/src/App.tsx`
- `client/e2e-test/e2e/my_career_plan.spec.ts`

## Lista de Consultores e Performance do Consultor no Plano de Carreira

Reestruturação da navegação do Plano de Carreira em subitens de menu e criação da tela consolidada **Lista de consultores** com pré-cálculo e persistência em DynamoDB com TTL de 2 meses.

### Comportamento e Regras
- **Menu em Subitens**:
  - O item **Plano de Carreira** no menu lateral expande-se em dois subitens acessíveis por SuperAdmins:
    1. **Performance do Consultor** (`#/career-plan`): acompanhamento detalhado individual com busca por usuário, cards de nível atual e target, tabela de requisitos e acompanhamento RT1 a RT6.
    2. **Lista de consultores** (`#/career-plan/consultants`): visão tabular consolidada de todos os consultores elegíveis (Sem Classificação, Alef e Beth).
- **Escopo e Métricas da Tabela**:
  - Inclui exclusivamente usuários ativos (`IsActive == true`) sem classificação (concorrendo a Alef) ou nos níveis Alef e Beth.
  - Colunas: Consultor (Nome e E-mail), Classificação Atual, Target de Classificação (com meta em R$), Produção Atual dos últimos 12 meses com percentual de atingimento (`R$ X (Y%)`), Retenção Estrita dos últimos 15 meses e botão de atalho ("Ver mais") para abrir a Performance do Consultor com o usuário já selecionado na URL (`#/career-plan?userId={id}`).
  - Filtros dinâmicos em tela:
    - Busca textual por nome ou e-mail.
    - Seleção de classificação atual (`Todas`, `Sem Classificação`, `Alef`, `Beth`).
    - Checkbox `Meta de produção atingida (≥ 100%)`: filtra consultores com atingimento de produção igual ou superior a 100%.
    - Checkbox `Retenção qualificada (≥ 79%)`: filtra consultores com taxa de retenção estrita (15 meses) igual ou superior a 79%.
    - Os filtros operam com conjunção lógica (`AND`) e resetam a paginação para a página 1 ao serem modificados.
- **Persistência em DynamoDB com TTL**:
  - Dados salvos na tabela `salesapp-data-cache` com chave `PK = CAREER_SNAPSHOT#LATEST` e `SK = USER#{userId}`.
  - Atributo nativo `TTL` com timestamp Unix Epoch configurado para 60 dias (2 meses).
  - Botão **Recalcular agora** na tela para acionamento sob demanda via endpoint `POST /api/career-plan/consultants/recalculate`.
  - Fallback automático e transparente em memória quando a tabela DynamoDB não estiver configurada no ambiente local/testes.
- **Scripts de Configuração AWS**:
  - Utilitário `scripts/aws-setup-career-plan-dynamo.sh` contendo comandos de criação da tabela DynamoDB, habilitação do TTL e IAM Policy.

### Arquivos Adicionados / Modificados
- `SalesApp.Api/CareerPlan/Repositories/ICareerPlanSnapshotRepository.cs`
- `SalesApp.Api/CareerPlan/Repositories/DynamoDbCareerPlanSnapshotRepository.cs`
- `SalesApp.Api/Controllers/CareerPlanController.cs`
- `SalesApp.Api/DTOs/CareerPlanDTOs.cs`
- `SalesApp.Api/Services/ICareerPlanService.cs`
- `SalesApp.Api/Services/CareerPlanService.cs`
- `SalesApp.Api/ReportFilters/Settings/DynamoDbSettings.cs`
- `SalesApp.Api/appsettings.json`
- `SalesApp.Api/Startup.cs`
- `SalesApp.IntegrationTests/CareerPlan/CareerPlanControllerTests.cs`
- `client/sales-dash/src/components/CareerPlanConsultantsPage.tsx`
- `client/sales-dash/src/components/Menu.tsx`
- `client/sales-dash/src/services/careerPlanService.ts`
- `client/sales-dash/src/App.tsx`
- `client/e2e-test/e2e/career_plan_progression.spec.ts`
- `scripts/aws-setup-career-plan-dynamo.sh`
- `FEATURES.md`

---

## Validador e Auditoria de Retenção do Plano de Carreira (`scripts/audit_career_plan.py`)

Utilitário de linha de comando para auditoria e validação de conformidade matemática entre as planilhas modelo do Plano de Carreira (como `plano-de-carreira-samuel.xlsx`) e as regras implementadas no backend (`SalesApp.Api/CareerPlan`).

### Comportamento e Regras
- **Paridade de Retenção (DASHBOARD C12 vs strictRetention 15m)**:
  - Comprova matematicamente que a célula `C12` da planilha (`PRODUCAO!F4 / PRODUCAO!E4`) calcula a retenção pela razão entre o valor das cotas ativas/retidas e o total de cotas na janela de 15 meses.
  - Valida que a fórmula de `strictRetention` de 15 meses do backend (`CareerMetricsCalculator` + `ReportRetentionCalculator`) reflete exatamente a mesma lógica da planilha.
  - Confirma que os níveis **Alef**, **Beth** e **Guimel** compartilham a mesma métrica de retenção (`C12 > 78.99%`, isto é, $\ge 79\%$) tanto na planilha quanto no banco de dados (`targetLevel.retention = 79`).
- **Execução Leve e Determinística**:
  - Implementado em Python puro (usando `zipfile` e `xml.etree.ElementTree` nativos), sem dependência de bibliotecas externas como `openpyxl` ou `pandas`.
  - Isola efeitos colaterais de I/O nas bordas e garante funções puras com tipagem estática via `dataclasses`.
- **Relatório Completo de Auditoria**:
  - Aponta dados do consultor, métricas totais, recálculo independente linha a linha, conferência da célula `C12`, comparação com o mínimo de 79% e status de qualificação para Alef, Beth e Guimel.

### Arquivos Adicionados / Modificados
- `scripts/audit_career_plan.py`
- `FEATURES.md`

---

## Níveis Canônicos de Classificação (Alef a Lamed) e Remoção de Níveis Legados

Reestruturação dos níveis de classificação (`ClassificationLevel`) do sistema para adotar os 12 níveis de progressão canônicos (Alef a Lamed), com metas, retenção, prêmios e ordenação encadeada (`NextLevelId`), removendo completamente os níveis legados (Bronze, Prata, Ouro) do seed e do banco de dados.

### Comportamento e Regras
- **12 Níveis Canônicos em Sequência Encadeada**:
  - **Alef**: Meta R$ 2.000.000,00 | Prêmio "ALMOÇO BATEL GRILL" | Próximo: Beth
  - **Beth**: Meta R$ 4.000.000,00 | Prêmio "VALE ZARA" | Próximo: Guimel
  - **Guimel**: Meta R$ 10.000.000,00 | Retenção 79% | Prêmio "CAMISA" | Próximo: Daleth
  - **Daleth**: Meta R$ 40.000.000,00 | Prêmio "RELÓGIO" | Próximo: Vav
  - **Vav**: Meta R$ 40.000.000,00 | Prêmio "CANETA MONT BLANC" | Próximo: Hé
  - **Hé**: Meta R$ 80.000.000,00 | Prêmio "TERNO OU BOLSA" | Próximo: Zayin
  - **Zayin**: Meta R$ 140.000.000,00 | Prêmio "CRUZEIRO" | Próximo: Heth
  - **Heth**: Meta R$ 240.000.000,00 | Prêmio "PUNTA CANA" | Próximo: Teth
  - **Teth**: Meta R$ 300.000.000,00 | Prêmio "VIAGEM PARA DISNEY" | Próximo: Iod
  - **Iod**: Meta R$ 500.000.000,00 | Prêmio "VIAGEM GRÉCIA E SANTORINI" | Próximo: Kaf
  - **Kaf**: Meta R$ 700.000.000,00 | Prêmio "VIAGEM DUBAI E MALDIVAS" | Próximo: Lamed
  - **Lamed**: Meta R$ 1.000.000.000,00 | Prêmio "VIAGEM VOLTA AO MUNDO" | Próximo: Nenhum (topo da carreira)
- **Remoção de Níveis Legados (Bronze, Prata, Ouro)**:
  - Níveis Bronze, Prata e Ouro removidos da lista de seeding inicial e expurgados automaticamente do banco pelo `DbSeeder` ao inicializar.
  - Vínculos legados de usuários com estes níveis (`UserClassification`) são limpos de forma limpa pelo seeder para evitar orfãos ou violações de chave estrangeira.
- **Resolução de Nível Inicial no Plano de Carreira**:
  - Como Alef é o novo nível raiz da cadeia (não é apontado como `NextLevel` por nenhum outro nível), usuários sem classificação atribuída são automaticamente avaliados para o nível Alef, garantindo que os requisitos de meta e produção sejam calculados sem mensagens de "Nenhum requisito configurado".

- **Guarda de Proteção do Seeder para Produção**:
  - `SeedClassificationLevels` no `DbSeeder.cs` foi protegido com a guarda `if (await context.ClassificationLevels.AnyAsync()) return;`, garantindo que se o banco já possuir quaisquer níveis de classificação cadastrados (como ocorre em Produção), nenhuma classificação existente será alterada, sobrescrita ou excluída pelo backend na inicialização.
- **Requisitos de Promoção dos Níveis Alef, Beth e Guimel**:
  - **Produção Ativa (`Prod. Ativa 12m (≥ 2 pagas)`)**: contratos com status estritamente `Active`, pagamento confirmado e pelo menos 2 parcelas pagas inferidas na janela dos últimos 12 meses fechados. Avaliado contra a meta de vendas do próximo nível (`targetLevel.salesGoal`).
  - **Retenção Estrita (`Retenção Estrita (15 meses)`)**: cálculo financeiro de retenção estrita na janela dos últimos 15 meses fechados considerando todos os contratos elegíveis (excluindo Desistente e AwaitingPayment), sem restrição de idade mínima de contrato (`minAgeMonths: 2` removido). Avaliado contra a meta de retenção do próximo nível (`targetLevel.retention`), com mínimo de 79% para Alef, Beth e Guimel.
- **Testes de Progressão Alef, Beth e Guimel (Integração e E2E Playwright)**:
  - **Teste de Integração (`CareerPlanControllerTests.cs`)**: comprova no backend que a regra de retenção estrita de 15 meses avalia os contratos elegíveis sem restrição de idade mínima de 2 meses, exigindo 79% de retenção, e que o requisito de produção valida exclusivamente a produção ativa com $\ge 2$ parcelas pagas.
  - **Testes E2E (`career_plan_progression.spec.ts`)**:
    - **Cenário Alef $\to$ Beth**: usuário no nível **Alef** com contrato ativo de R$ 4M alcançando 100% de produção ativa (`Prod. Ativa 12m (≥ 2 pagas)`) e 100% de retenção estrita contra a meta de 79% de Beth.
    - **Cenário Beth $\to$ Guimel (Sucesso)**: usuário no nível **Beth** com contratos ativos totalizando R$ 10.000.000,00 e retenção estrita 100% $\ge$ 79%, comprovando na tela `/#/career-plan` o objetivo **Guimel** (Meta R$ 10M, Retenção 79%, Prêmio CAMISA) com ambos os requisitos marcados como "Atingido" (100%).
    - **Cenário Beth $\to$ Guimel (Reprovação por Retenção)**: usuário no nível **Beth** com contratos Defaulted resultando em 50% de retenção estrita, exibindo o status "Não atingido".

### Arquivos Adicionados / Modificados
- `SalesApp.Api/Data/DbSeeder.cs`
- `SalesApp.IntegrationTests/CareerPlan/CareerPlanControllerTests.cs`
- `SalesApp.IntegrationTests/TestWebApplicationFactory.cs`
- `SalesApp.IntegrationTests/Users/ApprovalRequestsControllerIntegrationTests.cs`
- `client/e2e-test/e2e/admin_registration.spec.ts`
- `client/e2e-test/e2e/career_plan_progression.spec.ts`
- `client/e2e-test/playwright.config.ts`

---

## Janela de 14 Meses no Monitoramento de Saúde das Matrículas (`/#/monitoring/matricula-health`)

Restrição da verificação de saúde e atualização de matrículas e equipes para considerar exclusivamente os contratos cuja data de venda (`SaleStartDate`) esteja dentro dos últimos 14 meses (a partir do 1º dia do mês de 14 meses atrás). Contratos mais antigos são ignorados, garantindo que matrículas inativas há mais de 14 meses não gerem alarmes falsos de desatualização e que as contagens de contratos reflitam apenas o período operacionalmente monitorado.

### Comportamento e Regras
- **Filtro de Contratos por Data de Venda**:
  - Na consulta de integridade (`GetMatriculaHealthAsync`), a data de corte é calculada como o primeiro dia do mês de 14 meses atrás em UTC (`new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-14)`).
  - Apenas contratos ativos (`IsActive == true`), não desistentes e com `SaleStartDate >= cutoffDate` são consultados e computados.
- **Data da Última Atualização e Status de Saúde**:
  - A data de última atualização (`LastUpdate`) de cada matrícula é calculada como `Max(UpdatedAt)` entre os contratos pertencentes à janela de 14 meses.
  - O status (`Healthy`, `Warning`, `OutOfDate`, `Danger`) é derivado das horas decorridas desde esse `LastUpdate`.
- **Exclusão de Matrículas e Equipes Inativas**:
  - Matrículas que não possuem vendas/contratos nos últimos 14 meses são omitidas do resultado.
  - A aba de Equipes (`GetEquipesHealthAsync`) herda essa regra: equipes cujos membros não possuem matrículas com contratos recentes não exibem dados obsoletos.
- **Contagem de Contratos em Tela**:
  - A coluna "Qtd. Contratos" da tabela e o card de "Contratos Totais" no painel refletem estritamente o volume de contratos dentro da janela de 14 meses.

### Arquivos Adicionados / Modificados
- `SalesApp.Api/Repositories/MonitoringRepository.cs`
- `SalesApp.Tests/Repositories/MonitoringRepositoryTests.cs`
- `FEATURES.md`

---

## Plano de Carreira Parametrizável para SuperAdmin (`#/career-plan`)

Sistema configurável e orientado a regras JSON para cálculo e acompanhamento da evolução dos usuários no plano de carreira baseado na classificação (`usersClassification`). Disponível inicialmente para SuperAdmin com endpoints dedicados e interface de visualização.

### Comportamento e Regras
- **Parametrização via JSON Versionado (`career-plan.json`)**:
  - As regras para promoção a cada nível são expressas em uma árvore declarativa (`all` / `any` / condições).
  - Cada nível do JSON se associa à tabela de classificações (`ClassificationLevel`) pelo **nome** (case-insensitive).
  - Suporta referências diretas aos campos do nível cadastrados no banco de dados: `{ "ref": "targetLevel.salesGoal" }` para a meta em R$ e `{ "ref": "targetLevel.retention" }` para a retenção percentual.
  - Se a regra referenciar um campo não configurado no banco, o requisito é exibido como `"Meta não configurada"` (não atingido) sem quebrar o sistema.
  - Configuração global `closingDay: 15` para o fechamento mensal da apuração.
- **Data de Fechamento de Referência e Janelas de Meses Fechados (`CareerReferenceDate`)**:
  - A apuração considera o dia 15 mais recente que seja `<= hoje` (ex.: dia 23/10 utiliza 15/10; dia 10/10 utiliza 15/09).
  - Janelas de tempo (`windowMonths`) cobrem exclusivamente **meses fechados** antes do mês da data de referência (ex.: janela de 15 meses a partir de 15/10/2026 abrange o intervalo `[2025-07-01, 2026-10-01)`).
- **Cálculo Determinístico e Puro de Métricas (`CareerMetricsCalculator`)**:
  - Contratos avaliados são estritamente os do próprio consultor (`Contract.UserInternalId`).
  - Contratos com status `AwaitingPayment` ou `Active` com `HasPayment = false` são **excluídos de todas as métricas** (retenção e produção).
  - Contratos `Desistente` são **excluídos** da produção e do denominador da retenção.
  - **Produção**: soma do `TotalAmount` no período elegível.
  - **Retenção Estrita**: contratos `Defaulted` e em atraso (`Late1`, `Late2`, `Late3`) contam como perda no numerador; aproveita a lógica do motor puro `ReportRetentionCalculator`.
  - **Elegibilidade por Idade de Contrato**: suporta filtros declarativos como `minAgeMonths: 2` (ex.: no Guimel, apenas contratos com 2 ou mais meses completos entram na apuração de retenção).
- **Resolução de Nível e Progressão (`CareerLevelResolver`)**:
  - Se o usuário não possui nível ativo, o sistema busca automaticamente o nível-raiz da cadeia de progressão (nível que não é apontado como `NextLevel` de nenhum outro, ex.: Alef).
  - Se o usuário já possui um nível ativo, o alvo é o seu `NextLevel` cadastrado.
- **Métricas Consolidadas do Usuário**:
  - Exibe retenção normal (6m, 12m, 15m), retenção estrita (6m, 12m, 15m e 15m para contratos > 2 meses), produção geral (12m, 15m), produção ativa com parcelas pagas (`Prod. Ativa 12m (≥ 2 pagas)` considerando apenas contratos com status estritamente Ativo e ao menos 2 parcelas pagas inferidas), liderança de equipe ativa (`isTeamOwner`), total de membros ativos distintos nas equipes e equipes de consultores diretos (`directSubTeams`).
- **Acompanhamento de Contratos (RT1 a RT6 e RT Atual) para Usuários até Guimel**:
  - Tabela paginada (100 itens/página) renderizada logo abaixo de "Métricas Consolidadas do Usuário" na tela `/#/career-plan`.
  - Exibida exclusivamente para usuários sem nível atribuído (concorrendo a Alef) ou com nível atual Alef, Beth e Guimel (oculta a partir de Daleth).
  - Colunas: `Nº do Contrato`, `Cliente`, `Valor`, `Data do Contrato`, `Status`, `RT1`, `RT2`, `RT3`, `RT4`, `RT5`, `RT6`, `RT ATUAL`.
  - **Filtro de Contratos**: Janela de venda dos últimos 15 meses (`SaleStartDate >= hoje - 15 meses`), sem limite mínimo de idade de contrato, excluindo contratos `Desistente`, `AwaitingPayment` e com `HasPayment == false`.
  - **Inferência de Atraso e Pagamentos**:
    - `Active`: 0 meses de atraso; `Late1`: 1 mês; `Late2`: 2 meses; `Late3`: 3 meses; `Defaulted`: 4 meses de atraso;
    - Meses pagos inferidos = `max(0, idade - atraso)`.
  - **Sinais dos Indicadores**:
    - RT1 a RT6: 🟢 Verde para meses pagos ($i \le \text{pagos}$); 🟡 Amarelo para meses em atraso ($\text{pagos} < i \le \text{idade}$); ⚪ Branco com borda cinza para meses não vencidos ($i > \text{idade}$).
    - RT Atual: 🔴 Vermelho se houver qualquer mês em atraso; 🟢 Verde se o contrato estiver 100% em dia.
- **Interface Web Alinhada ao Design System (`CareerPlanPage.tsx`, `CareerPlanPage.css`)**:
  - Envelopada como filha direta do Mantine `AppShell` (`<Menu>`), eliminando sobreposição de layout ou blocos brancos vazios no topo da tela.
  - Cabeçalho padronizado com `<Title order={2} style={{ color: '#1c1c1e', fontWeight: 700 }}>`, subtítulo descritivo e botão de ação `Atualizar`.
  - Cards de transição de nível ("Nível Atual" e "Próximo Nível (Objetivo)") com acentos de borda superior em gradiente (indigo e teal).
  - Tabela de requisitos com `Table.ScrollContainer`, `<Table striped highlightOnHover>`, badges semânticos e barras de progresso `<Progress>`.
  - Painel de métricas consolidadas em cartões individuais com alto contraste visual e `<Tooltip>` informativo em cada cartão detalhando fórmulas, regras de cálculo e critérios de exclusão ao passar o mouse.
  - Estados claros para carregamento com `<Loader>`, erro com `<Alert>` e estado vazio premium (`IconTrophy`) quando nenhum usuário estiver selecionado.
- **Segurança e Restrição de Acesso**:
  - Endpoints `GET /api/career-plan/users/{userId}`, `GET /api/career-plan/users/{userId}/contracts-rt` e `GET /api/career-plan/config` restritos a `SuperAdmin`.
  - Item de navegação no menu lateral (`Menu.tsx`) exibido apenas para o perfil SuperAdmin.

### Arquivos Adicionados / Modificados
- `SalesApp.Api/CareerPlan/career-plan.json`
- `SalesApp.Api/CareerPlan/CareerPlanConfig.cs`
- `SalesApp.Api/CareerPlan/CareerPlanConfigParser.cs`
- `SalesApp.Api/CareerPlan/CareerPlanConfigValidator.cs`
- `SalesApp.Api/CareerPlan/CareerReferenceDate.cs`
- `SalesApp.Api/ContractEligibility.cs`
- `SalesApp.Api/CareerPlan/CareerMetricsCalculator.cs`
- `SalesApp.Api/CareerPlan/ContractPaymentTracking.cs`
- `SalesApp.Api/CareerPlan/CareerRuleEvaluator.cs`
- `SalesApp.Api/CareerPlan/CareerLevelResolver.cs`
- `SalesApp.Api/CareerPlan/CareerPlanConfigProvider.cs`
- `SalesApp.Api/DTOs/CareerPlanDTOs.cs`
- `SalesApp.Api/Services/ICareerPlanService.cs`
- `SalesApp.Api/Services/CareerPlanService.cs`
- `SalesApp.Api/Controllers/CareerPlanController.cs`
- `SalesApp.Api/Data/DbSeeder.cs`
- `SalesApp.Api/Program.cs`
- `SalesApp.Api/Startup.cs`
- `SalesApp.Api/SalesApp.Api.csproj`
- `SalesApp.Tests/CareerPlan/CareerReferenceDateTests.cs`
- `SalesApp.Tests/CareerPlan/ContractEligibilityTests.cs`
- `SalesApp.Tests/CareerPlan/CareerMetricsCalculatorTests.cs`
- `SalesApp.Tests/CareerPlan/ContractPaymentTrackingTests.cs`
- `SalesApp.Tests/CareerPlan/CareerPlanConfigParserTests.cs`
- `SalesApp.Tests/CareerPlan/CareerRuleEvaluatorTests.cs`
- `SalesApp.Tests/CareerPlan/CareerLevelResolverTests.cs`
- `SalesApp.Tests/CareerPlan/CareerPlanJsonFileValidationTests.cs`
- `SalesApp.IntegrationTests/CareerPlan/CareerPlanControllerTests.cs`
- `SalesApp.IntegrationTests/TestStartup.cs`
- `SalesApp.IntegrationTests/TestWebApplicationFactory.cs`
- `SalesApp.IntegrationTests/SalesApp.IntegrationTests.csproj`
- `client/sales-dash/src/services/careerPlanService.ts`
- `client/sales-dash/src/components/ContractRtTable.tsx`
- `client/sales-dash/src/components/CareerPlanPage.tsx`
- `client/sales-dash/src/components/CareerPlanPage.css`
- `client/sales-dash/src/components/Menu.tsx`
- `client/sales-dash/src/App.tsx`
- `client/e2e-test/e2e/career_plan_progression.spec.ts`
- `FEATURES.md`

---
## Isolamento de Tokens por Matrícula e Detecção Imediata de Credenciais Inválidas no Scraper AVA PRO

Mecanismo de segurança e resiliência na autenticação do AVA PRO e extração de dados do PowerBI (tanto para extração geral quanto consultor), garantindo que tokens nunca sejam compartilhados entre matrículas distintas, que alterações de senha invalidem o cache imediatamente e que senhas incorretas sejam interrompidas de forma precoce sem acionar timeouts ou permitir scrapes falsos-positivos.

### Comportamento e Regras
- **Isolamento de Cache por Matrícula e Hash de Senha**:
  - No `tokenManager.js`, tanto o cache em memória quanto os tokens de consultor em disco são particionados por matrícula (`consultorToken_${matricula}.json`).
  - Cada entrada de cache armazena um hash SHA-256 da senha. Ao solicitar um token em cache, se a senha fornecida tiver hash diferente da senha com a qual o token foi obtido, o cache é invalidado imediatamente e descartado.
  - O arquivo legado global `templates/consultorToken.json` é automaticamente removido, impedindo que uma matrícula utilize tokens gerados por outra.
- **Detecção Precoce de Erros de Autenticação no AVA PRO**:
  - Interceptação de respostas HTTP não-200 na rota de login (`/bifrost/login`), interrompendo o fluxo antes do timeout de rede.
  - Varredura de textos de aviso na tela de login, incluindo avisos de tentativas restantes antes de bloqueio (`"Usuário ou senha inválida. Você ainda possui mais X tentativas antes do bloqueio..."`), senhas expiradas e credenciais incorretas.
  - Verificação se o campo de input de senha continua visível na página após submissão, impedindo declaração prematura de sucesso de login.
  - Requisito estrito do token `avaJwt`: o login no AVA PRO só é considerado bem-sucedido (`loginSuccess = true`) se o JWT for efetivamente capturado.
- **Disjuntor e Status de Credencial no Backend (`SalesApp.Api`)**:
  - No `ScrapeController.cs`, `CredentialStatus` só é marcado como `"ok"` se a extração/teste obtiver sucesso completo (`success == true`).
  - Em caso de falha de login, marca rigorosamente `"wrong-password"`, acionando o disjuntor de segurança que impede novas tentativas automáticas e evita o bloqueio da conta no AVA PRO.
  - No `SaveConfig`, chamadas de `TestOnSave` tratam falhas de conectividade (`HttpRequestException` / timeout de rede) quando o scraper opera em modo assíncrono (Fargate/SQS), salvando as credenciais com `CredentialStatus = null` sem disparar erro 500 no salvamento.
  - No `worker.js`, mensagens SQS com falha de `"wrong-password"` são excluídas da fila imediatamente, prevenindo retentativas desnecessárias em senhas erradas.

### Arquivos Adicionados / Modificados
- `pbi-scraper/tokenManager.js`
- `pbi-scraper/auth.js`
- `pbi-scraper/captureTemplate.js`
- `pbi-scraper/extractorConsultor.js`
- `pbi-scraper/worker.js`
- `pbi-scraper/test-auth-errors.js`
- `SalesApp.Api/Controllers/ScrapeController.cs`

---

## Conferência de Contratos em Lote (`#/admin-tools/compare-contracts`)

Ferramenta administrativa exclusiva para `superadmin`, acessível pelo menu "Ferramentas Admin", permitindo colar uma lista de números de contratos (separados por vírgula ou por quebra de linha) para realizar uma busca e comparação global no sistema (incluindo contratos ativos e excluídos via soft-delete).

### Comportamento e Regras
- **Entrada Flexível**:
  - Aceita listas de números de contrato (`ContractNumber`) coladas em uma textarea, separadas por vírgula ou por quebra de linha.
  - Normaliza os números removendo espaços em branco em excesso e descartando entradas vazias.
- **Detecção de Duplicidades na Entrada**:
  - Identifica automaticamente números repetidos informados na lista de entrada.
  - Exibe uma tabela dedicada de "Contratos duplicados na lista" caso existam repetições, alertando o usuário.
- **Busca Global Completa**:
  - Consulta o banco de dados globalmente sem restrição de equipe ou hierarquia.
  - Inclui contratos excluídos (`IsActive == false`), permitindo rastrear o histórico completo.
  - Para cada número único informado, exibe:
    1. **Número do Contrato**: O identificador do contrato consultado.
    2. **Pra quem está atribuído**: Nome do usuário proprietário, "Não atribuído" se desvinculado, ou "-" se inexistente no banco de dados.
    3. **Valor**: Valor total do contrato (`TotalAmount`) formatado em moeda (R$), ou "-" se não encontrado.
    4. **Data**: Data de início/venda (`SaleStartDate`) formatada em `DD/MM/AAAA`, ou "-" se não encontrado.
    5. **Está no sistema**: Badge visual indicando `Sim` ou `Não`.
    6. **Contrato excluído**: Badge indicando `Sim` (se excluído/inativo), `Não` (se ativo), ou "-" (se não cadastrado).
- **Exportação em XLSX**:
  - Botão para download direto do relatório em formato Excel (`.xlsx`) estilizado com cabeçalho formatado, formatação de moeda e abas separadas para os resultados e para a lista de contratos duplicados.
- **Segurança**:
  - Acesso restrito a `superadmin` validado tanto no frontend (menu restrito) quanto no backend (`AdminToolsController` com validação de claims e email).

### Arquivos Adicionados / Modificados
- `SalesApp.Api/DTOs/AdminCheckContractsDto.cs`
- `SalesApp.Api/Controllers/AdminToolsController.cs`
- `SalesApp.Tests/AdminCheckContractsTests.cs`
- `client/sales-dash/src/services/apiService.ts`
- `client/sales-dash/src/components/AdminTools/ContractComparisonTool.tsx`
- `client/sales-dash/src/components/Menu.tsx`
- `client/sales-dash/src/App.tsx`

---

## Geração Automática de Artigos de Conhecimento com IA (Gemini Flash Lite) (`salesapp-helpdesk` / `#/document`)

Alimentação autônoma da base de documentação e FAQ a partir de dúvidas resolvidas no Helpdesk, utilizando o modelo Gemini Flash Lite (`gemini-2.5-flash-lite`). Ao marcar uma pergunta como "Resolvido", o sistema oferece a opção de sintetizar o problema e sua solução em formato de artigo de documentação, alimentando dinamicamente as seções "Como Fazer" (`#/document/como-fazer/%`) ou "Perguntas Frequentes" (`#/document/documentacao/%`) para servir como base de conhecimento futura para atendimento automatizado com IA.

### Comportamento e Regras
- **Confirmação e Processamento Assíncrono**:
  - Ao alterar o status de uma dúvida para `Resolvido` (seja pelo botão de ação rápida ou no seletor de status), o sistema abre uma janela de confirmação perguntando se o usuário deseja gerar um resumo automático com IA.
  - Se confirmado (`generateSummary: true`), a requisição HTTP retorna imediatamente o status atualizado, e a sintetização do artigo ocorre em segundo plano via `Task.Run` no backend, sem travar a navegação do usuário.
- **Classificação e Síntese via Gemini Flash Lite**:
  - O serviço `GeminiLlmService` envia a pergunta original, contexto de origem e toda a cadeia de mensagens e respostas para a API do Gemini Flash Lite.
  - O próprio modelo de IA classifica o artigo como `FAQ` ou `COMO_FAZER`, define um título objetivo, formata a resposta técnica em Markdown limpo e gera um slug amigável único (ex: `como-solicitar-novo-contrato-retroativo`).
  - Caso a chave de API `GEMINI_API_KEY` não esteja presente no ambiente ou o serviço esteja inacessível, um mecanismo inteligente de fallback heurístico sintetiza a resposta preservando a continuidade operacional sem erros para o usuário.
- **Armazenamento no DynamoDB (`salesapp-helpdesk`)**:
  - Salvo na mesma tabela DynamoDB seguindo Single-Table Design (`PK = KB#ARTICLES`, `SK = CAT#<CATEGORY>#SLUG#<slug>`).
  - Consulta eficiente por categoria utilizando a chave primária e operador `begins_with`, sem uso de operações `Scan` (totalmente compatível com as permissões IAM restritas da AWS).
- **Indexação Dinâmica e Navegação Integrada**:
  - A página inicial da documentação (`#/document`) consulta a API de artigos e exibe links categorizados com o distintivo de IA (`IA`), direcionando para as rotas correspondentes (`#/document/como-fazer/:slug` ou `#/document/documentacao/:slug`).
  - O componente visualizador `DocumentPage` carrega primeiramente o arquivo estático markdown; caso não encontre, realiza fallback automático para buscar o artigo gerado por IA no DynamoDB via API, renderizando o conteúdo completo em Markdown com badge indicativo de geração por IA.

### Arquivos Adicionados / Modificados
- `SalesApp.Api/Helpdesk/Models/KnowledgeBaseArticle.cs`
- `SalesApp.Api/Helpdesk/Repositories/IKnowledgeBaseRepository.cs`
- `SalesApp.Api/Helpdesk/Repositories/DynamoDbKnowledgeBaseRepository.cs`
- `SalesApp.Api/Helpdesk/Services/IGeminiLlmService.cs`
- `SalesApp.Api/Helpdesk/Services/GeminiLlmService.cs`
- `SalesApp.Api/Helpdesk/DTOs/HelpdeskDtos.cs`
- `SalesApp.Api/Helpdesk/Services/IHelpdeskService.cs`
- `SalesApp.Api/Helpdesk/Services/HelpdeskService.cs`
- `SalesApp.Api/Helpdesk/Controllers/HelpdeskController.cs`
- `SalesApp.Api/Startup.cs`
- `client/sales-dash/src/services/apiService.ts`
- `client/sales-dash/src/components/Document/HelpdeskModal.tsx`
- `client/sales-dash/src/components/Document/DocumentIndex.tsx`
- `client/sales-dash/src/components/Document/DocumentPage.tsx`
- `client/sales-dash/public/docs/documentacao/perguntas-frequentes.md`

---

## FAQ Privado e Sistema de Dúvidas Integrado (`salesapp-helpdesk` / `#/documents`)

Sistema de suporte e FAQ privado integrado à Central de Ajuda e a todas as telas do sistema, permitindo que usuários do tipo `admin` enviem dúvidas com captura automática de contexto, e `superadmins` visualizem e respondam todas as perguntas através de um repositório serverless DynamoDB seguindo Single-Table Design.

### Comportamento e Regras
- **Banco de Dados (DynamoDB `salesapp-helpdesk`)**:
  - Tabela independente com modelo OneTable (`PK`, `SK`) e índice global secundário (`GSI1` com `GSI1PK`, `GSI1SK`).
  - Entidade de Pergunta Principal (`FAQ#<id>` / `METADATA`), Mensagens da Conversa (`MSG#<timestamp>#<id>`) e Histórico de Edição da Pergunta Original (`HIST#<timestamp>#V<version>`).
- **Níveis de Acesso e Isolamento**:
  - **Admins**: Podem enviar perguntas e visualizam exclusivamente o seu próprio histórico de perguntas e respostas. Nenhum admin tem visibilidade sobre dúvidas de outros admins.
  - **Superadmins**: Acesso irrestrito para visualizar todas as perguntas enviadas no sistema, responder em threads estilo chat e filtrar por status.
  - **Consultores (`user`)**: Não possuem acesso ao envio nem ao painel privado, preservando o foco operacional.
- **Ciclo de Status**:
  - `Não lido` (status inicial na criação da dúvida).
  - `Lida` (marcado pelo superadmin ao tomar conhecimento).
  - `Pendente` (quando há ação ou resposta em aguardo).
  - `Resolvido` (pode ser marcado ou reaberto por qualquer um dos envolvidos na conversa).
- **Botão Flutuante "?" (Helpdesk)**:
  - Exibido para admins e superadmins em todas as telas da aplicação, sempre visível no canto superior direito sem necessidade de rolar a página para baixo (`scrollY`), permitindo acesso imediato à abertura de dúvidas de qualquer janela sem interferir na usabilidade.
  - Ao clicar, abre o modal de criação já preenchendo automaticamente a URL de origem da dúvida.
- **Upload de Imagem na Dúvida**:
  - Permite anexar imagem (PNG, JPG, WebP, GIF até 10MB) diretamente ao registrar uma pergunta (`FileButton`), com pré-visualização instantânea e opção de remoção.
  - Validação estrita no backend e frontend: apenas imagens são aceitas (vídeos e outros arquivos não são permitidos).
  - A imagem anexada é persistida e exibida no cabeçalho da dúvida para o SuperAdmin e Admin na thread de conversa.
- **Painel Central de Dúvidas**:
  - Integrado ao rodapé da Central de Documentação/Ajuda (`#/documents`).
  - Permite aos admins ver suas próprias dúvidas e aos superadmins gerenciar todas as perguntas com filtros por status e respostas em tempo real.
- **Notificação e Alertas**:
  - Selo numérico vermelho (Badge) dinâmico no item de menu "Ajuda", indicando a contagem de dúvidas em status "Não lido" ou "Pendente".

### Arquivos Adicionados / Modificados
- `SalesApp.Api/Helpdesk/Models/HelpdeskQuestion.cs`
- `SalesApp.Api/Helpdesk/DTOs/HelpdeskDtos.cs`
- `SalesApp.Api/Helpdesk/Repositories/IHelpdeskRepository.cs`
- `SalesApp.Api/Helpdesk/Repositories/DynamoDbHelpdeskRepository.cs`
- `SalesApp.Api/Helpdesk/Services/IHelpdeskService.cs`
- `SalesApp.Api/Helpdesk/Services/HelpdeskService.cs`
- `SalesApp.Api/Helpdesk/Controllers/HelpdeskController.cs`
- `SalesApp.Api/ReportFilters/Settings/DynamoDbSettings.cs`
- `SalesApp.Api/Startup.cs`
- `SalesApp.Api/appsettings.json`
- `client/sales-dash/src/services/apiService.ts`
- `client/sales-dash/src/components/Document/HelpdeskModal.tsx`
- `client/sales-dash/src/components/Document/HelpdeskSection.tsx`
- `client/sales-dash/src/components/Document/StickyHelpButton.tsx`
- `client/sales-dash/src/components/Document/DocumentIndex.tsx`
- `client/sales-dash/src/components/Menu.tsx`
- `client/sales-dash/src/App.tsx`
- `SalesApp.IntegrationTests/Helpdesk/HelpdeskIntegrationTests.cs`
>>>>>>> development

---

## Período Padrão de 15 Meses e Detecção de Senha Expirada no Scraper

Configuração da UI para sugerir por padrão a extração dos últimos 15 meses (preservando a opção de "Todas as datas") e detecção explícita de "Senha expirada" no portal AVA PRO, integrando com o disjuntor de lote e aviso visual no dashboard.

### Problema e Causa Raiz
- Ao cadastrar uma nova conta de scrape, o modal pré-selecionava "Todas as datas (Sem filtro)" por padrão, o que levava usuários a extrair desnecessariamente todo o histórico de anos anteriores.
- Ao tentar autenticar com uma senha expirada no AVA PRO, a página de login não realizava redirecionamento e exibia o aviso de alerta: `"Senha expirada. Por favor, redefina sua senha."`. O robô (Puppeteer) aguardava o redirecionamento que nunca ocorria até estourar o timeout, resultando em falsos timeouts de 5 minutos na tela em vez de apontar imediatamente a senha expirada e destacar o card da conta em vermelho.

### Comportamento e Regras
- **Período Padrão de 15 Meses na UI (`ScrapeDashboard.tsx`)**:
  - Novas contas iniciam com `dateMode = '15'` e `defaultStartMonth` calculado para 15 meses atrás (`calculateRelativeMonth(15)`).
  - A opção `"Todas as datas (Sem filtro)"` continua disponível para seleção explícita caso o usuário queira raspar toda a base.
  - Para extrações manuais de Consultor (`ScrapeController.cs`), meses múltiplos configurados são unificados em uma única chamada consolidada (ex.: `"2025-08,2025-09,...,2026-10"`), executando em apenas 1 job rápido em vez de 15 jobs paralelos.
- **Detecção de Senha Expirada no Fargate / Puppeteer (`auth.js`, `captureTemplate.js`, `scrape.js`)**:
  - Adicionado o helper puro `detectLoginErrorText` para identificar termos como `"senha expirada"`, `"redefina sua senha"` e `"usuário ou senha inválida"` tanto no DOM renderizado da página quanto em respostas HTTP.
  - No `captureTemplate.js` e `auth.js`, após submeter o formulário de login, o DOM é inspecionado. Se o aviso de senha expirada estiver presente ou a página permanecer em `/login`, é lançado imediatamente `AuthError('wrong-password', 'Senha expirada. Por favor, redefina sua senha no AVA PRO.')`.
  - No `worker.js`, o status `'wrong-password'` aciona o disjuntor para a matrícula (`markAuthFailure`) e aborta o lote inteiro (`abortRun`), notificando o backend via callback com o motivo claro.
  - No backend e na UI, a conta é marcada com `credentialStatus = 'wrong-password'`, destacando o card de vínculos em vermelho com o badge `"Senha Expirada / Inválida"`.

### Arquivos Adicionados / Modificados
- `client/sales-dash/src/components/Scrape/ScrapeDashboard.tsx`
- `pbi-scraper/auth.js`
- `pbi-scraper/captureTemplate.js`
- `pbi-scraper/scrape.js`
- `pbi-scraper/test-auth-errors.js`
- `SalesApp.Api/Controllers/ScrapeController.cs`

---

## Agendamento com Período Dinâmico e Timeout Adaptativo no Scraper

Resolução automática do período de extração em execuções agendadas e cálculo dinâmico do timeout de monitoramento no visualizador de logs do DynamoDB.

### Problema e Causa Raiz
- O serviço de agendamento em background (`ScrapeSchedulerService.cs`) disparava as extrações com `scrapeDate = null`, ignorando a configuração da conta (`DefaultStartMonth`) e forçando o robô na nuvem a varrer toda a base histórica legada (mais de 94 mil contratos).
- Paralelamente, o leitor de logs do DynamoDB (`ScrapeDynamoLogService.cs`) aplicava um timeout estático de 5 minutos para status `Pending` e `Running`, marcando falsamente processos como "Tempo limite excedido (Timeout)" na tela do usuário, mesmo quando a execução na nuvem seguia em andamento e terminava com sucesso no S3.

### Comportamento e Regras
- **Período Dinâmico no Agendador (`ScrapeSchedulerService.ResolveScheduledScrapeDate`)**:
  - Inspeciona o `config.DefaultStartMonth` da conta.
  - Se preenchido (ex.: `"2026-08"`), calcula os meses até o mês atual em UTC.
  - Para o modo `"consultor"`, concatena os meses separados por vírgula (`"2026-08,2026-09,2026-10"`), permitindo que o robô faça a extração em uma única consulta semântica direta.
  - Para o modo `"geral"`, envia o primeiro mês do intervalo.
  - Se nulo ou vazio, mantém `null` ("Todos os meses").
- **Timeout Adaptativo de Monitoramento (`ScrapeDynamoLogService.CalculateJobTimeoutMinutes`)**:
  - Quando houver meses definidos: `Timeout = 5 minutos base + (Quantidade de Meses × 3 minutos)`.
  - Exemplos: 1 mês = 8 min; 3 meses = 14 min; 15 meses = 50 min.
  - Quando não houver meses informados (`null` / "Todos os meses"): `Timeout = 60 minutos`.
  - Transições para `Failed` por timeout só ocorrem após o tempo limite calculado com base no volume esperado.

### Arquivos Adicionados / Modificados
- `SalesApp.Api/Services/ScrapeSchedulerService.cs`
- `SalesApp.Api/Services/ScrapeDynamoLogService.cs`
- `SalesApp.Tests/Services/ScrapeSchedulerAndTimeoutTests.cs`

---

## Perguntas Frequentes (FAQ) & Regras do Sistema (`#/document/documentacao/perguntas-frequentes`)

Seção oficial de Perguntas e Respostas na Central de Documentação/Ajuda, detalhando tanto as regras técnicas de importação de contratos e atualização de vínculos com matrículas divergentes (baseadas no arquivo técnico de auditoria `MD/QA.txt`) quanto as principais dúvidas operacionais e regras de negócio do sistema.

### Comportamento e Regras
- **Navegação por Âncoras**: Sumário com links diretos para cada uma das perguntas e respostas frequentes.
- **Regras Técnicas de Importação de Contratos**:
  - Explicação completa do comportamento de importação (`ImportExecutionService.cs`) quando um contrato na planilha possui matrícula divergente da cadastrada no sistema.
  - Tabela comparativa e detalhamento da flag `updateMatriculaOnExisting` (`true` vs `false`), retenção do consultor atribuído (`UserInternalId`), vínculo automático em `UserMatriculas` e auditoria em `MatriculaChanges`.
  - Confirmação de que o status (`ContractStatusId`, `RawStatus`), valores e data de atualização sempre são sincronizados pela planilha independentemente da matrícula.
- **Perguntas Operacionais e Comerciais**:
  - Prazos e necessidade do cadastro imediato de contratos pelo botão `+ Novo` em Meus Contratos para evitar atraso no pagamento de comissões.
  - Esclarecimento sobre o status "Aguardando importação" em Contratos Solicitados.
  - A importância de manter sempre uma equipe ativa (sem data final) no Calendário de Equipes.
  - Funcionamento e objetivo do módulo de Perguntas e Respostas (`#/qa`).
- **Acesso na Central de Ajuda**: Link adicionado no card "Documentação" em `DocumentIndex.tsx`.

### Arquivos Adicionados / Modificados
- `client/sales-dash/public/docs/documentacao/perguntas-frequentes.md`
- `client/sales-dash/src/components/Document/DocumentIndex.tsx`

---

## Manual Operacional: Como Usar Solicitações (`#/document/como-fazer/como-usar-solicitacoes`)

Manual operacional passo a passo detalhando o funcionamento completo do módulo de Solicitações (`#/requests`), estruturado com índice de âncoras para navegação rápida e mini how-tos explicativos e concisos para cada um dos 6 tipos de solicitação do sistema.

### Comportamento e Regras
- **Padrão de Navegação por Âncoras**: O documento possui um índice no início permitindo saltar diretamente para qualquer um dos 6 fluxos:
  1. `Alteração de Superior (E-mail)`
  2. `Solicitar o uso da matrícula do gestor`
  3. `Eu sou Guimel agora, quero criar minha equipe`
  4. `Solicitação de Nível de Classificação`
  5. `Solicitação de Matrícula (Proprietário)`
  6. `Solicitação de Perfil Administrador (Role Admin)`
  7. `Como Acompanhar o Status da Solicitação`
- **Conteúdo Didático e Conciso**: Cada subtópico explica claramente o cenário real de uso ("Quando usar"), os campos obrigatórios a preencher e o fluxo de aprovação com o impacto imediato na conta após o aceite do gestor ou SuperAdmin.
- **Acompanhamento de Status**: Instruções claras sobre as abas "Minhas Solicitações" e "Pendentes de Aprovação", detalhando o significado dos badges coloridos (Pendente, Aprovado e Rejeitado com justificativa).
- **Referência Visual e Central de Documentos**: Print ilustrativo do modal integrado ao cabeçalho e link adicionado ao card "Como Fazer" na Central de Documentação (`#/document`).

### Arquivos Adicionados / Modificados
- `client/sales-dash/public/docs/como-fazer/como-usar-solicitacoes.md`
- `client/sales-dash/public/docs/images/solicitacoes-criar-nova.png`
- `client/sales-dash/src/components/Document/DocumentIndex.tsx`

---

## Contratos Deletados e Restauração (Undo) em Ferramentas Admin (`#/admin-tools/deleted-contracts`)

Ferramenta administrativa sob o menu **Ferramentas Admin** para auditar, visualizar e restaurar contratos que foram excluídos logicamente (*soft delete* com `IsActive == false`). A interface oferece filtros combinados por número de contrato (com opção de busca exata ou parcial), filtro por equipe, paginação de 50 itens e ação de restauração (Undo) protegida por modal de confirmação e validação de duplicidade ativa.

### Comportamento e Regras
- **Acesso Restrito**:
  - Exclusivo para usuários com permissão de Superadministrador (`superadmin@salesapp.com`, `superadmin@test.com` ou claim `system:superadmin`).
  - Item acessível sob o menu **Ferramentas Admin -> Contratos Deletados**.
- **Filtros e Busca**:
  - **Número de Contrato**: Campo de texto para busca por número. Por padrão, realiza correspondência exata.
  - **Busca Parcial**: Checkbox (desativado por padrão) que, quando habilitado, permite buscar por qualquer trecho do número do contrato.
  - **Equipe**: Seleção suspensa (*dropdown*) contendo todas as equipes cadastradas no sistema, com opção "Todas as equipes". Filtra considerando o vínculo histórico do vendedor com a equipe na data de início da venda do contrato (`SaleStartDate`).
  - **Botões Buscar e Limpar**: Permite disparar a consulta manualmente e limpar todos os filtros aplicados.
- **Tabela de Dados**:
  - Exibe as colunas:
    1. **Nº Contrato**: número identificador do contrato.
    2. **Cliente**: nome do cliente ou `—` se não informado.
    3. **Vendedor**: nome do consultor/vendedor responsável.
    4. **Status**: badge padronizado com o status do contrato.
    5. **Equipe**: equipe à qual o contrato pertencia no momento da venda.
    6. **Cota**: número da cota ou `—`.
    7. **Total**: valor total do contrato formatado em moeda brasileira (R$).
    8. **Data Início**: data de início do contrato (`DD/MM/AAAA`).
    9. **Ações**: botão de restauração com ícone de desfazer (*Undo*).
- **Restauração (Undo)**:
  - Ao clicar em "Restaurar", um modal de confirmação exibe o resumo dos dados do contrato.
  - Ao confirmar, o backend valida se já existe algum outro contrato ativo (`IsActive == true`) com o mesmo número.
  - Se houver conflito com contrato ativo existente, a restauração é rejeitada com código 409 e aviso explicativo ao usuário.
  - Em caso de sucesso, o contrato tem seu status alterado para `IsActive = true`, data de atualização renovada, notificação toast exibida e a listagem é atualizada automaticamente.
- **Paginação**:
  - Paginação de 50 registros por página com indicador de página e contador total de registros.

### Arquivos Adicionados / Modificados
- `SalesApp.Api/Controllers/AdminToolsController.cs`
- `SalesApp.Tests/AdminDeletedContractsTests.cs`
- `client/sales-dash/src/services/apiService.ts`
- `client/sales-dash/src/components/AdminTools/DeletedContractsTool.tsx`
- `client/sales-dash/src/components/Menu.tsx`
- `client/sales-dash/src/App.tsx`
- `FEATURES.md`

---

## Guia do Consultor e Manual de Boas Práticas (`#/document/documentacao/guia-do-consultor`)

Documentação direcionada aos consultores de vendas com foco motivacional e instrucional, destacando os benefícios do sistema, como acompanhar a tela Meus Contratos, como registrar novas vendas e visão de futuro com IA.

### Comportamento e Regras
- **Público e Acesso**: Redigido com foco motivacional para os consultores de vendas, acessível pela rota `#/document/documentacao/guia-do-consultor`.
- **Benefícios Apresentados**: Acompanhamento de produção consolidada em tempo real (total geral, ativo e atrasado), curva de produção, índice de retenção de cancelamentos, exportação em `.xlsx` e garantia de apuração correta para comissões e plano de carreira.
- **Leitura da Tela Meus Contratos**: Explicação detalhada dos filtros por período/matrícula/equipe, colunas da tabela de vendas, cards de resumo e gráficos com prints ilustrativos.
- **Inclusão de Contratos**: Passo a passo com o botão `+ Novo` em Meus Contratos e inclusão do vídeo tutorial passo a passo embutido.
- **Alerta de Comissão**: Destaque para o registro imediato logo após a venda, reforçando que a falta de registro pode reter o pagamento da comissão até a regularização.
- **Contratos Pendentes**: Explicação de que o status "Aguardando importação" em Contratos Solicitados é normal e que a vinculação é automática após a atualização da base pelo gestor.
- **Visão de IA**: Seção dedicada apresentando a visão de futuro onde ferramentas de Inteligência Artificial irão analisar dados históricos para oferecer insights personalizados e aumentar as vendas.

### Arquivos Adicionados / Modificados
- `client/sales-dash/public/docs/documentacao/guia-do-consultor.md`
- `client/sales-dash/public/docs/images/meus-contratos-visao-geral.png`
- `client/sales-dash/public/docs/images/meus-contratos-graficos-pendentes.png`
- `client/sales-dash/public/docs/images/meus-contratos-atribuir-contrato.png`

---

## Resolução de Dicionários PowerBI DSR (`ValueDicts`) — Correção de Cota e Literais Numéricos

Mecanismo puro e determinístico de resolução de `ValueDicts` no `parseDSR` para scraper Consultor e Padrão, eliminando a substituição indevida de valores literais numéricos (como `Cota` e `NO_Endereco`) por índices de dicionário em JavaScript.

### Problema e Causa Raiz
- No protocolo DSR do Power BI, colunas dicionarizadas (`DN`) enviam os top 100 valores mais frequentes como índices inteiros (`0..99`) e valores fora do dicionário como strings literais (ex.: `'82'`, `'28'`, `'2'`).
- Em JavaScript, o acesso a arrays via string numérica (`arr["82"]`) é convertido internamente no índice inteiro (`arr[82]`). Com isso, valores literais como a cota `'82'` eram erroneamente substituídos pelo 83º elemento do dicionário (`'964'`/`'154'`).
- Apenas valores `>= 100` escapavam porque excediam o tamanho do dicionário (`undefined ?? val`).

### Comportamento e Regras
- **Detecção Automática e Pura (`resolveDictValue`)**:
  - `string`: Tratado estritamente como valor literal. Nunca consulta o dicionário.
  - `number` (inteiro `>= 0` e `< dict.length`): Tratado como índice do dicionário e resolvido para `dict[val]`.
  - Qualquer outro valor (`null`, `undefined`, números fora do range ou frações): Retornado intacto.
- **Abrangência**:
  - Centralizado em `pbi-scraper/dsrDict.js` e consumido por `pbi-scraper/scrapeConsultor.js` e `pbi-scraper/extractor.js`.
  - Corrige automaticamente todas as colunas com `ValueDicts` (`Cota`, `NO_Endereco`, etc.).

### Arquivos Adicionados / Modificados
- `pbi-scraper/dsrDict.js`
- `pbi-scraper/scrapeConsultor.js`
- `pbi-scraper/extractor.js`
- `pbi-scraper/test-extractorConsultor.js`

---

## Painel de Inconsistências de Equipes e Correção sob Demanda (`#/admin-tools/team-inconsistencies`)

Ferramenta administrativa sob o menu **Ferramentas Admin** para mapear, auditar e resolver pontualmente inconsistências estruturais entre usuários, proprietários e períodos de equipes, com recomendação inteligente, exportação nativa em XLSX e prevenção de inconsistências futuras.

### Comportamento e Regras
- **Mapeamento de Inconsistências**:
  - `OwnerWithoutActiveMembership`: Usuário configurado como proprietário de uma equipe (`Team.OwnerUserInternalId`), mas que não possui vínculo de vigência ativo (`UserTeam`) como membro nesta equipe.
  - `MultipleActiveMemberships`: Usuário que possui dois ou mais vínculos de equipe ativos simultaneamente (`EndDate == null || EndDate > UtcNow`).
  - `ActiveInInactiveTeam`: Usuário com vínculo de equipe ativo em uma equipe desativada/inativa (`Team.IsActive == false`).
  - `ContractsWithoutActiveTeam`: Usuário ativo com contratos registrados no sistema, mas sem nenhuma equipe ativa atualmente ("Sem equipe").
- **Auditoria e Visualização em Ferramentas Admin**:
  - Exibe cartões de resumo por categoria de inconsistência.
  - Tabela com filtros de tipo de inconsistência e busca por nome, email, equipe e supervisor.
  - Exibição do supervisor do usuário (`ParentEmail`, `ParentUserName` e `ParentTeamName`).
  - Histórico cronológico completo de equipes do usuário (datas de início/fim e status da equipe).
- **Resolução sob Demanda (Botão "Migrar")**:
  - Nenhum ajuste automático em massa é aplicado no banco de dados.
  - Ao clicar em "Migrar", o modal exibe a **Recomendação do Sistema** (equipe destino sugerida e data do 1º contrato), permitindo ao administrador revisar ou alterar a equipe destino, data de início, data de término, posse como proprietário e encerramento de conflitos.
- **Exportação XLSX**:
  - Botão "Exportar XLSX" para download direto de planilha Excel nativa gerada via `EPPlus` contendo dados completos, supervisor, histórico de equipes e recomendações.
- **Regras Preventivas de Integridade**:
  - `TeamsController.MapToTeamResponse`: o dono de uma equipe só é retornado se for membro ativo da equipe (`m.IsActive`).
  - `TeamsController.AddMembers` e `TeamMembersModal`: adição de membro na equipe utiliza a data do 1º contrato do vendedor (ou hoje se não houver contratos), eliminando a data retroativa estática de 8 anos atrás e prevenindo falsos conflitos.
  - `TeamsController.AssignTeam` e `UpdateMemberDates`: ao encerrar a vigência de um usuário em uma equipe da qual era proprietário, a posse da equipe é desvinculada (`OwnerUserInternalId = null`).
  - `UsersController.MapToUserResponse`: `CurrentTeamName` prioriza equipes ativas (`Team.IsActive`) com início mais recente (`StartDate DESC`).

### Arquivos Adicionados / Modificados
- `SalesApp.Api/DTOs/AdminTeamInconsistenciesDTOs.cs`
- `SalesApp.Api/Controllers/AdminToolsController.cs`
- `SalesApp.Api/Controllers/TeamsController.cs`
- `SalesApp.Api/Controllers/UsersController.cs`
- `SalesApp.IntegrationTests/AdminTools/TeamInconsistenciesIntegrationTests.cs`
- `client/sales-dash/src/components/AdminTools/TeamInconsistenciesTool.tsx`
- `client/sales-dash/src/components/AdminTools/TeamInconsistenciesTool.css`
- `client/sales-dash/src/components/TeamMembersModal.tsx`
- `client/sales-dash/src/components/Menu.tsx`
- `client/sales-dash/src/App.tsx`
- `client/sales-dash/src/services/apiService.ts`

---

## Sistema de Documentação e Manuais Integrados (`#/document`)

Módulo integrado de documentação técnica e manuais operacionais "Como Fazer" diretamente no cliente web, com renderização de Markdown e suporte nativo a exportação de PDF.

### Comportamento e Regras
- **Padrão de Roteamento**:
  - `#/document`: Exibe o índice central com cartões para **Como Fazer** (tutoriais) e **Documentação** (referência técnica).
  - `#/document/{secao}/{topico}`: Carrega dinamicamente o arquivo Markdown correspondente de `public/docs/{secao}/{topico}.md`.
- **Renderização e Mídias Suportadas**:
  - Renderização via `react-markdown`, `remark-gfm` e `rehype-raw`.
  - Suporte completo a formatação GitHub Flavored Markdown (tabelas, alertas, blocos de código).
  - Suporte a imagens locais armazenadas em `public/docs/images/` ou links de imagem remotos via `![alt](/docs/images/...)` ou `![alt](url)`.
  - Suporte a vídeos incorporados via `<iframe>` (YouTube, Vimeo) ou tags `<video>` HTML nativas.
- **Exportação para PDF**:
  - Botão "Exportar PDF" dedicado no cabeçalho do documento (`window.print()`).
  - Folha de estilo de impressão `@media print` otimizada que oculta menus, sidebars e botões de navegação, expande a tipografia e anota links no papel impresso/PDF.

### Estrutura de Pastas de Documentos
- `client/sales-dash/public/docs/como-fazer/`: Manuais e tutoriais passo a passo.
- `client/sales-dash/public/docs/documentacao/`: Documentação e guias do sistema.
- `client/sales-dash/public/docs/images/`: Imagens e capturas de tela para os manuais.

### Arquivos Adicionados / Modificados
- `client/sales-dash/src/components/Document/DocumentPage.tsx`
- `client/sales-dash/src/components/Document/DocumentIndex.tsx`
- `client/sales-dash/src/components/Document/Document.css`
- `client/sales-dash/src/App.tsx`
- `client/sales-dash/public/docs/como-fazer/como-importar-contratos-powerbi.md`
- `client/sales-dash/public/docs/documentacao/introducao.md`

---

## Otimização de Responsividade e Navegação Mobile Geral (Usuários, Meus Contratos, Solicitações, Matrículas, Equipes, Meu Usuário)

Padronização da experiência móvel com visual de **app nativo** em 6 telas centrais do sistema, eliminando quebras de layout, travamentos de scroll e transbordamento horizontal.

### Comportamento e Regras
- **`Usuarios` (`UsersPage.css`)**:
  - No celular (< 768px), a barra de busca e o filtro de status são empilhados verticalmente com largura total (`width: 100%`).
  - O container `.users-container` passa a respeitar `width: 100%`, `box-sizing: border-box`, `padding: 12px` e `overflow-x: hidden`.
  - Botões de ação do cabeçalho assumem largura total empilhada.
- **`Meus Contratos` (`MyContractsPage.css`, `MyContractsPage.tsx`)**:
  - Ações do cabeçalho (`Ajuda`, `Atualizar`, `Exportar`, `Novo`) organizadas em grid flexível no celular, evitando transbordamento.
  - Filtros de período e seletores `MultiSelect` de matrícula e equipe empilhados verticalmente.
  - Pílulas de seleção contidas com limite de largura e reticências (`text-overflow: ellipsis; max-width: 100%`).
  - Rolagem horizontal contida estritamente no container da tabela.
- **`Solicitações` (`RequestsPage.css`, `RequestsPage.tsx`)**:
  - Adicionadas media queries responsivas no mobile.
  - As tabelas de solicitações pendentes e enviadas foram envolvidas no container de rolagem horizontal (`.requests-table-container`), permitindo navegação fluida em telas estreitas sem estourar o card ou a tela.
  - Botão de nova solicitação empilhado com largura total.
- **`Matrículas` (`MatriculasPage.css`)**:
  - A barra de pesquisa e o filtro de status foram convertidos em layout empilhado a 100% de largura no mobile, removendo a restrição de largura fixa (`width: 200px`) que causava desalinhamentos.
  - Rolagem lateral isolada no container da tabela.
- **`Equipes` (`TeamsPage.css`)**:
  - Adicionadas media queries responsivas no mobile.
  - Cabeçalho e botões (`Atualizar`, `Nova Equipe`) empilhados a 100% de largura.
  - Todos os 4 filtros (texto, status, estados e lojas) organizados em coluna vertical com `width: 100%` e `min-width: 0`, eliminando larguras mínimas fixas que extrapolavam o viewport.
  - Pílulas do MultiSelect contidas com truncamento de texto.
- **`Meu Usuário` (`MyProfilePage.css`, `MyProfilePage.tsx`, `UserProfile.css`)**:
  - Importação de `MyProfilePage.css` conectada ao componente e remoção de estilos inline rígidos.
  - Cabeçalho empilhado no mobile com botão de solicitação ocupando largura total.
  - Ajuste do layout de cabeçalho do perfil, avatar centralizado e metadados empilhados em 1 coluna.
  - Lista de matrículas e ações de edição de senha/perfil com ajuste tátil para telas móveis.

### Arquivos Modificados
- `client/sales-dash/src/components/UsersPage.css`
- `client/sales-dash/src/components/MyContractsPage.css` e `MyContractsPage.tsx`
- `client/sales-dash/src/components/RequestsPage.css` e `RequestsPage.tsx`
- `client/sales-dash/src/components/MatriculasPage.css`
- `client/sales-dash/src/components/TeamsPage.css`
- `client/sales-dash/src/components/MyProfilePage.css` e `MyProfilePage.tsx`
- `client/sales-dash/src/components/UserProfile/UserProfile.css`

---

## Responsividade Mobile e Correção de Layout na Página de Contratos (`/#/contracts`)

Aprimoramento da interface e experiência de usuário (UI/UX) em dispositivos móveis na tela de gerenciamento de contratos (`/#/contracts`), solucionando quebras visuais, transbordamento horizontal e colapso de texto na paginação.

### Comportamento e Regras
- **Paginação Responsiva com Visual Mobile App (`Pagination.tsx`, `Pagination.css`)**:
  - No celular (< 640px), os controles de paginação se organizam em um card tátil com layout empilhado:
    - Linha superior: botões de navegação táteis (`← Anterior` e `Próxima →`) com dimensões compactas isoladas (`width: auto !important; flex: 0 0 auto !important;`), ladeando o indicador central (`Página X de Y` e subtítulo com o total).
    - O texto do indicador de página é estruturado com `white-space: nowrap;` para prevenir colapso vertical de palavras/letras.
    - Linha inferior: seletor de "Itens por página:" com botões de tamanho de página em pílulas limpas (`[50] [100] [500]`).
  - No desktop, mantém o layout inline com espaçamento justificado (`space-between`).
- **Isolamento de Escopo CSS Global (`UsersPage.css`, `Pagination.css`)**:
  - A regra legada em `UsersPage.css` (`.pagination-btn { width: 100% }`) no breakpoint mobile foi escopada para `.pagination .pagination-btn`, eliminando o vazamento global de largura de botão que deformava a paginação em outras telas.
- **Contenção e Truncamento de Filtros MultiSelect (`ContractsPage.css`, `ContractsPage.tsx`)**:
  - Pílulas de seleção de múltiplos valores (como Usuários com nomes longos e e-mails, Equipes, Matrículas e Status) são contidas em 100% da largura máxima com truncamento por reticências (`ellipsis`), evitando expansão horizontal forçada do viewport.
  - Inputs e selects do grid de filtros adotam `width: 100%`, `min-width: 0` e `box-sizing: border-box`.
- **Botão "Limpar Filtros" no Mobile**:
  - No celular, expande para 100% da largura (`width: 100%`, `align-self: stretch`) para facilitar a interação por toque.
- **Isolamento da Rolagem Lateral da Tabela (`.contracts-table-container`)**:
  - A rolagem horizontal fica restrita exclusivamente ao container da tabela de contratos (`overflow-x: auto; -webkit-overflow-scrolling: touch;`), prevenindo qualquer vazamento de scroll para o container principal da página e mantendo cabeçalho, botão `+ Criar` e filtros perfeitamente alinhados na largura da tela.

### Arquivos Modificados / Criados
- `client/sales-dash/src/components/Pagination.css`: Folha de estilos responsiva para a paginação móvel e desktop com isolamento de botões e texto anti-colapso.
- `client/sales-dash/src/components/Pagination.tsx`: Estruturação semântica de spans para página e total de itens.
- `client/sales-dash/src/components/Pagination.test.tsx`: Testes unitários do componente de paginação.
- `client/sales-dash/src/components/UsersPage.css`: Isolamento da regra de largura de botão para escopo local.
- `client/sales-dash/src/components/ContractsPage.css`: Ajustes de largura, contenção do grid, truncamento de pílulas do Mantine MultiSelect, botão de limpar filtros e isolamento do container da tabela.
- `client/sales-dash/src/components/ContractsPage.tsx`: Aplicação de estilos consistentes `MULTI_SELECT_STYLES` nos componentes MultiSelect.

---

## Permissão Exclusiva de Gerenciamento Total de Reports e Views para o Master SuperAdmin

Concede permissão exclusiva ao usuário **Master SuperAdmin** (identificado pelo e-mail configurado em `AdminInfo:MasterSuperAdminEmail` em `appsettings.json`, com valor padrão `"superadmin@salesapp.com"` e aceitando `"superadmin@test.com"` para automação de testes) para gerenciar irrestritamente qualquer relatório (`ReportFilter`) e painel/view (`ReportView`) em todo o sistema.

### Comportamento e Regras
- **Escopo Exclusivo do Master SuperAdmin**:
  - **Listagem Universal**: Lista todos os relatórios e views existentes no sistema, inclusive relatórios e views **privados** criados por outros usuários ou por outros superadministradores.
  - **Edição Universal**: Permite abrir, modificar e salvar alterações em qualquer relatório ou view, mantendo o `UserId` original do autor no registro.
  - **Exclusão Universal**: Permite excluir qualquer relatório ou view do sistema, localizando o registro na partição do seu autor original (`SK = #U-{userId}#REP-{id}` ou `#U-{userId}#VIEW-{id}`) e efetuando a remoção correta no DynamoDB.
- **Isolamento e Segurança para Demais Superadmins**:
  - Usuários com papel `superadmin` comuns continuam estritamente restritos:
    - Podem listar apenas seus próprios relatórios/views privados e relatórios compartilhados.
    - Tentativas de editar ou excluir relatórios/views pertencentes a outros usuários retornam `403 Forbidden`.
- **Configuração Centralizada**:
  - Propriedade: `AdminInfo:MasterSuperAdminEmail` (mapeada na classe `AdminInfoOptions`).
  - Fallback padrão no código para `"superadmin@salesapp.com"`.
- **Interface Web (`ReportListPage`, `ReportResultsPage`, `ViewsListPage`)**:
  - Reconhecimento automático do e-mail do Master SuperAdmin.
  - Exibição de relatórios e views privados de outros usuários com um badge indicativo *"Outro Usuário"*.
  - Habilitação dos botões de ação "Editar" e "Excluir" em todos os cards e páginas de resultados.

### Arquivos Modificados
- `SalesApp.Api/Models/Configuration/AdminInfoOptions.cs`: Adição da propriedade `MasterSuperAdminEmail`.
- `SalesApp.Api/appsettings.json`: Configuração de `"MasterSuperAdminEmail": "superadmin@salesapp.com"` sob `"AdminInfo"`.
- `SalesApp.Api/ReportFilters/Repositories/IReportFilterRepository.cs` e `DynamoDbReportFilterRepository.cs`: Métodos `ListAllAsync()` e `GetAnyByIdAsync(filterId)`.
- `SalesApp.Api/ReportViews/Repositories/IReportViewRepository.cs` e `DynamoDbReportViewRepository.cs`: Métodos `ListAllAsync()` e `GetAnyByIdAsync(viewId)`.
- `SalesApp.Api/ReportFilters/Services/ReportFilterService.cs`: Injeção de `IOptions<AdminInfoOptions>`, verificação de `IsMasterSuperAdminEmail`, listagem completa via `ListAllAsync`, busca global via `GetAnyByIdAsync` e deleção/atualização autorizada mantendo o `filter.UserId`.
- `SalesApp.Api/ReportViews/Services/ReportViewService.cs`: Injeção de `IOptions<AdminInfoOptions>` e aplicação das mesmas regras do Master SuperAdmin.
- `client/sales-dash/src/components/Reports/ReportListPage.tsx`: Reconhecimento de `isMasterSuperadmin`, exibição de relatórios privados de terceiros com badge e liberação de botões de edição/exclusão.
- `client/sales-dash/src/components/Reports/ReportResultsPage.tsx`: Habilitação do botão "Editar" para Master SuperAdmin em relatórios de outros usuários.
- `client/sales-dash/src/components/Reports/ViewsListPage.tsx`: Reconhecimento de `isMasterSuperadmin`, exibição de views privadas de terceiros e liberação de botões de edição/exclusão.
- `SalesApp.Tests/Services/ReportFilterServiceTests.cs`: Testes unitários para Master SuperAdmin (ListAll, GetAny, Update e Delete de outros usuários) e asserção de `403` para superadmin regular.
- `SalesApp.Tests/Services/ReportViewServiceTests.cs`: Testes unitários para ReportViewService validando as regras do Master SuperAdmin e restrições de superadmin regular.

---

## Atribuição em Lote de Usuários Sem Equipe à Equipe do Gestor (Modificação em Lote)

Implementa uma nova aba ("Usuários Sem Equipe") no painel de Modificação em Lote (`BatchPage`), sob "Ferramentas do Admin", permitindo visualizar todos os usuários que não pertencem a nenhuma equipe atualmente, inspecionar o histórico de vínculo, filtrar e selecionar usuários e atribuí-los em lote à equipe cujo gestor direto (`parentUser`) é o proprietário (`owner`).

### Comportamento e Regras
- **Aba "Usuários Sem Equipe" em Modificação em Lote (`#/batch`)**:
  - Restrita aos superadministradores autorizados (`superadmin@salesapp.com` ou `superadmin@test.com`).
  - Lista todos os usuários com cadastro ativo (`IsActive == true`) que atualmente **não possuem equipe ativa** (ou seja, sem registro em `UserTeam` com `EndDate == null || EndDate > DateTime.UtcNow`).
- **Detecção do Histórico de Equipe**:
  - Diferencia usuários que nunca tiveram equipe (`historyStatus = "never"`, Badge: "Nunca teve equipe") daqueles que já tiveram equipe no passado mas estão sem equipe atualmente (`historyStatus = "past_member"`, Badge: "Sem equipe atual (já pertenceu)").
- **Avaliação de Elegibilidade**:
  - Usuário com `parentUser` que é proprietário (`owner`) de equipe ativa: classificado como **Elegível**, exibindo a equipe de destino.
  - Usuário sem `parentUser`: classificado como **Inelegível** (motivo: *"Sem gestor direto"*).
  - Usuário cujo `parentUser` não é proprietário de nenhuma equipe ativa: classificado como **Inelegível** (motivo: *"Gestor não é proprietário de nenhuma equipe"*).
- **Ações e Seleção em Lote**:
  - Checkbox individual por linha e checkbox "master" no cabeçalho.
  - Botão "Selecionar Todos" (seleciona todos os visíveis no filtro atual) e "Desmarcar Todos".
  - Filtro por texto (nome, email ou gestor) e filtro por status ("Todos", "Apenas Elegíveis", "Apenas Inelegíveis").
  - Botão "Adicionar Selecionados à Equipe do Gestor (X)": executa a atribuição em lote.
- **Regras de Atribuição**:
  - Apenas usuários elegíveis são atribuídos. Se o `parentUser` não for owner ou se o usuário não tiver `parentUser`, o usuário é pulado e reportado no resumo de ignorados.
  - A data de início do vínculo é fixada em **`2022-01-01`** (`2022-01-01T00:00:00Z`) com término nulo (`EndDate = null`), tornando o usuário membro ativo da equipe.
  - Após a conclusão, exibe o painel de resultados com contadores (Total Processados, Adicionados com Sucesso, Ignorados) e listas detalhadas com motivos, recarregando a tabela de usuários sem equipe automaticamente.

### Arquivos Modificados
- `SalesApp.Api/DTOs/BatchDTOs.cs`: Novos DTOs `UnassignedUserDto`, `BatchAssignUnassignedToOwnerTeamRequest`, `BatchAssignUnassignedToOwnerTeamResult`.
- `SalesApp.Api/Controllers/BatchController.cs`: Novos endpoints `GET /api/batch/users-without-team` e `POST /api/batch/team/assign-unassigned-to-owners`.
- `SalesApp.IntegrationTests/Users/BatchControllerIntegrationTests.cs`: Testes de integração validando permissões, listagem de sem equipe com histórico/elegibilidade e processamento da atribuição em lote com data fixa 2022-01-01.
- `client/sales-dash/src/services/apiService.ts`: Tipos `UnassignedUser`, `BatchAssignUnassignedRequest`, `BatchAssignUnassignedResult` e métodos `getUsersWithoutTeam`, `assignUnassignedToOwnerTeams`.
- `client/sales-dash/src/components/BatchPage.tsx`: Aba "Usuários Sem Equipe", tabela preview com seleção individual e master, badges de histórico/elegibilidade, filtros e exibição de resultados.

---

## Filtro de Status do Vendedor, Coluna "Membro Ativo" e Padrão Histórico em Reports

Implementa melhorias no módulo de Relatórios (`ReportFormPage` e `ReportFilterService`), introduzindo o filtro por ativação de vendedor, a coluna de saída "Membro Ativo" e tornando o vínculo temporal histórico com equipes o padrão para relatórios.

### Comportamento e Regras
- **Filtro "Status do Vendedor (Cadastro)" (`userIsActive`)**:
  - Novo seletor presente na seção de filtros de dados do formulário de relatórios.
  - Opções:
    - **"Todos"** (`all` / `null`): Padrão do sistema. Não restringe contratos por status de ativação do vendedor.
    - **"Usuário ativado"** (`true`): Filtra apenas contratos cujos vendedores possuem cadastro ativo no sistema (`user.IsActive == true`).
    - **"Usuário desativado"** (`false`): Filtra apenas contratos cujos vendedores estão inativos/desativados no sistema (`user.IsActive == false`).
- **Coluna de Saída "Membro Ativo" (`Users_Contract|memberActive`)**:
  - Nova coluna selecionável no catálogo sob `Users_Contract` (Vendedor).
  - Retorna **"Sim"** caso o cadastro do vendedor esteja ativo (`c.User != null && c.User.IsActive`) e **"Não"** caso esteja desativado (`!c.User.IsActive`), ou **"—"** caso não haja vendedor associado.
  - Não é adicionada compulsoriamente aos relatórios; permanece disponível para inclusão manual conforme necessidade.
- **Padrão Histórico de Vínculo com Equipe (Calendário de Equipe em Reports)**:
  - O filtro de equipes (`teamMembershipMode`) agora adota por padrão o modo **"📅 Histórico do período"** (`historical`).
  - Garante que os contratos permaneçam vinculados e visíveis na equipe à qual o vendedor pertencia na **data da venda**, conforme a linha do tempo do calendário de equipes (`TeamMembershipResolver.IsMembershipActiveForSale`), mesmo que o vendedor tenha migrado de equipe ou sido desativado posteriormente.
  - O usuário ainda pode alternar manualmente para o modo *"👤 Membros atuais"* (`current`) quando desejar listar apenas contratos de consultores que continuam na equipe no dia atual.

### Arquivos Modificados
- `SalesApp.Api/ReportFilters/Models/FilterConfig.cs`: Adição da propriedade `UserIsActive`.
- `SalesApp.Api/ReportFilters/DTOs/CreateReportFilterRequest.cs`: Suporte a `UserIsActive` no DTO de requisição `FilterConfigRequest`.
- `SalesApp.Api/ReportFilters/DTOs/ReportFilterResponse.cs`: Adição de `UserIsActive` no DTO de resposta `FilterConfigResponse`.
- `SalesApp.Api/ReportFilters/Validators/ReportFilterValidationRules.cs`: Reconhecimento de `UserIsActive` no validador `ValidateFilterConfig`.
- `SalesApp.Api/ReportFilters/Services/ReportFilterService.cs`:
  - Campo `"memberActive"` em `GetAvailableColumns` (`Users_Contract`) e resolução "Sim"/"Não" em `ResolveField`.
  - Filtro em memória de `fc.UserIsActive` sobre a lista de contratos.
  - Padrão de `TeamMembershipMode` ajustado para `historical` (caso não seja explicitamente "current").
  - Mapeamentos de requisição/resposta em `MapToResponse` e `MapFilterConfig`.
- `client/sales-dash/src/services/reportFilterService.ts`: Propriedade `userIsActive` na interface TypeScript `FilterConfig`.
- `client/sales-dash/src/components/Reports/ReportFormPage.tsx`:
  - Metadados de `'Users_Contract|memberActive'` e rótulo em `getFieldLabel`.
  - Novo controle de seleção para "Status do Vendedor (Cadastro)" com opções "Todos" (padrão), "Usuário ativado" e "Usuário desativado".
  - Inversão da ordem e ajuste das descrições do seletor de vínculo com equipe e loja para priorizar o histórico do período.
  - Mapeamento e persistência de `userIsActive` e `teamMembershipMode`.

---

## Filtro de Licenciamento, Exportação XLSX Filtrada e Coluna Usuário Pai em Monitoramento > Licenças

Implementa melhorias no módulo de monitoramento de licenças (`LicensingPage`), adicionando filtro de status de licença, exportação em planilha XLSX que respeita todos os filtros ativos (status e busca textual) e inclusão da coluna "Usuário Pai" informando o email do superior imediato acompanhado de sua equipe ativa.

### Comportamento e Regras
- **Filtro de Licenciamento (`Licenciados`, `Não licenciados`, `Todos`)**:
  - Adicionado seletor na barra de controle da seção "Detalhamento dos Usuários".
  - Opção padrão: **"Licenciados"** (`licensed`), exibindo apenas os usuários que atingiram a quantidade mínima de dias ativos no mês.
  - Opção **"Não licenciados"** (`unlicensed`): exibe usuários abaixo da quantidade mínima de dias.
  - Opção **"Todos"** (`all`): exibe a lista completa de usuários considerados.
  - A paginação é reiniciada automaticamente ao alterar o filtro.
- **Exportação XLSX Alinhada aos Filtros**:
  - O endpoint de exportação `GET /api/monitoring/licensing/export-xlsx` agora suporta os parâmetros de query `status` e `search`.
  - Ao clicar em "Exportar Planilha", o arquivo XLSX gerado reflete rigorosamente os mesmos usuários visíveis na listagem filtrada (combinando o status da licença e qualquer termo de busca textual digitado).
- **Coluna "Usuário Pai" na Tabela e no XLSX**:
  - Nova coluna posicionada imediatamente após a coluna "Equipe".
  - Exibe o email do usuário pai seguido de sua respectiva equipe ativa entre parênteses: `email@domain (Equipe)`.
  - Caso o usuário pai exista mas não possua equipe ativa vinculada no momento, exibe `email@domain (Sem Equipe)`.
  - Caso o usuário não possua usuário pai cadastrado (`ParentUserId` nulo), exibe `-`.
  - A mesma coluna e formatação são reproduzidas na planilha `.xlsx` exportada.

### Arquivos Modificados
- `SalesApp.Api/DTOs/LicensingDTOs.cs`: Adição da propriedade `ParentUser` ao `UserLicenseDetailDto`.
- `SalesApp.Api/Repositories/MonitoringRepository.cs`: Inclusão de `ParentUser` na query e mapeamento de `ParentUser` com email e equipe ativa do usuário pai (ou "Sem Equipe" / "-").
- `SalesApp.Api/Controllers/MonitoringController.cs`: Suporte a `status` e `search` no endpoint de exportação XLSX, e adição da coluna "Usuário Pai" no arquivo gerado.
- `SalesApp.IntegrationTests/Contracts/MonitoringTests.cs`: Testes de integração validando o retorno do campo `ParentUser` e a exportação com filtros de status e busca.
- `client/sales-dash/src/services/contractService.ts`: Atualização da interface `UserLicenseDetail` e função `exportLicensingXlsx` com parâmetros `status` e `search`.
- `client/sales-dash/src/services/contractService.test.ts`: Testes unitários para a função `exportLicensingXlsx`.
- `client/sales-dash/src/components/Monitoring/LicensingPage.tsx`: Inclusão do dropdown de status de licença (padrão Licenciados), coluna Usuário Pai na tabela e repasse dos filtros na exportação.

---

## Derivação de Status de Cotas para o Scrape do Tipo Consultor (`Late1`, `Late2`, `Late3`, `AwaitingPayment`, `Desistente`, `Defaulted`)

Enriquece e padroniza a importação do relatório da Carteira do Consultor (Power BI) no backend C#. Como o relatório bruto do Consultor apresenta apenas as situações `"Normal"` e `"Excluido"`, o sistema avalia múltiplos indicadores financeiros (parcelas em atraso, parcelas pagas, última data de pagamento e data da venda) para classificar cada cota com a mesma granularidade e precisão do dashboard analítico.

### Regras de Negócio Implementadas
- **Situação `Excluido`**:
  - Se `Sum(2 Rel Carteira.Quant.Parcelas Pagas) == 0`: Status derivado para **`Desistente`**.
  - Se `Quant.Parcelas Pagas > 0` (ou não especificado): Status derivado para **`Defaulted`**.
- **Situação `Normal`**:
  - **Sem Pagamento** (`2 Rel Carteira.Últ.Pagto Parcela` nula, vazia ou `"0"`):
    - Se a data da venda (`2 Rel Carteira.Data.Venda` / `SaleStartDate`) for **inferior ou igual a 30 dias** em relação à data atual: Status derivado para **`AwaitingPayment`** (aguardando primeiro pagamento).
    - Se a data da venda for **superior a 30 dias**:
      - Se `Sum(2 Rel Carteira.Quant.Parcelas em Atraso) >= 3`: **`Late3`**
      - Se `Quant.Parcelas em Atraso == 2`: **`Late2`**
      - Se `Quant.Parcelas em Atraso == 1`: **`Late1`**
      - Se não houver parcelas em atraso registradas: **`AwaitingPayment`**
  - **Com Pagamento** (`2 Rel Carteira.Últ.Pagto Parcela` preenchida com data válida e diferente de `"0"`):
    - Se `Quant.Parcelas em Atraso >= 3`: **`Late3`**
    - Se `Quant.Parcelas em Atraso == 2`: **`Late2`**
    - Se `Quant.Parcelas em Atraso == 1`: **`Late1`**
    - Se `Quant.Parcelas em Atraso == 0` (ou ausente): **`Active`** (Normal)
- **Identificação Determinística**:
  - O serviço `ConsultorStatusEvaluator` detecta se a linha pertence ao relatório do Consultor a partir das colunas `2 Rel Carteira.Definição.Situação`, `Quant.Parcelas em Atraso` e `Quant.Parcelas Pagas`.
  - Caso o registro não seja do Consultor ou não contenha essas métricas, o mapeamento padrão de `Situação Cobrança` permanece inalterado.

### Arquivos Modificados
- `SalesApp.Api/Services/ConsultorStatusEvaluator.cs`: Serviço puro e determinístico contendo a lógica de derivação de status e detecção de linhas do Consultor.
- `SalesApp.Api/appsettings.json`: Mapeamentos adicionados em `ScrapeImportMappings` para `"OverdueInstallments"` e `"PaidInstallments"`.
- `SalesApp.Api/Services/ImportExecutionService.cs`: Integração de `ConsultorStatusEvaluator`, extração robusta de parcelas em atraso/pagas e tratamento do valor `"0"` como ausência de pagamento.
- `SalesApp.IntegrationTests/appsettings.json`: Sincronização dos mapeamentos para o ambiente de testes de integração.
- `SalesApp.IntegrationTests/Imports/ConsultorStatusEvaluatorTests.cs`: Testes unitários para todas as variações e condições limites da derivação de status.
- `SalesApp.IntegrationTests/Imports/ScrapeImportValidationAndDecompositionTests.cs`: Teste de integração de ponta a ponta validando persistência no banco dos status derivados para o Consultor.

---

## Alinhamento de Mapeamento de Status `Desistente` e `Awaiting Payment` (`Tem Pagamento?`) nos Scrapes e Template `contractDashboard`

Garante total paridade de dados entre as extrações automatizadas via Scrape (tanto modo Geral quanto modo Consultor) e a importação manual via template `contractDashboard`, tratando com fidelidade o status canônico `Desistente` e a detecção de contratos aguardando primeiro pagamento (`HasPayment == false` / `Awaiting Payment`).

### Comportamento e Regras
- **Preservação do Status `Desistente` no Scraper Geral (`pbi-scraper/extractor.js`)**:
  - Corrigido o algoritmo de pós-processamento de status: anteriormente, qualquer registro com `Dt Cancelamento` preenchida tinha seu status sobrescrito incondicionalmente para `'EXCLUIDO'` (mapeado para `Defaulted`).
  - O scraper agora prioriza e preserva valores de status legítimos contendo `desist` (`Desistente`), evitando que cotas canceladas por desistência sejam tratadas como cancelamento comum.
  - No backend, `ContractStatusMappings` em `appsettings.json` inclui aliases canônicos adicionais: `"Desistência"`, `"DESISTÊNCIA"`, `"Desistencia"`, `"DESISTENCIA"`.
- **Mapeamento de `Tem Pagamento?` / `HasPayment` no Scraper Geral**:
  - Adicionado suporte às colunas `"Tem Pagamento?"`, `"Tem Pagamento"`, `"TemPagamento"`, `"tbl_cotas.tem_pagamento"` e `"tem_pagamento"` em `ScrapeImportMappings.Mappings` apontando para o campo de modelo `HasPayment`.
- **Dedução de `Tem Pagamento?` e `HasPayment` no Scraper Consultor (`scrapeConsultor.js`, `extractorConsultor.js` e backend)**:
  - O relatório do Consultor no Power BI não possui coluna booleana explícita de pagamento, mas disponibiliza a coluna `"2 Rel Carteira.Últ.Pagto Parcela"`.
  - **No scraper (`pbi-scraper`)**: Durante a conversão de queries DSR e deduplicação de linhas, o scraper injeta dinamicamente a coluna `"Tem Pagamento?"` (`'Sim'` quando há data válida de último pagamento e `'Não'` quando for nula/vazia).
  - **No backend (`ImportExecutionService.cs`)**: Fallback de dupla camada na importação de `contractDashboard`: caso o campo `HasPayment` esteja ausente no registro, o serviço inspeciona a coluna `"2 Rel Carteira.Últ.Pagto Parcela"` / `"LastPaymentDate"`. Se vazia/nula, atribui `HasPayment = false`; se preenchida com data, atribui `HasPayment = true`.
  - Contratos ativos (`Normal` / `Active`) com `HasPayment == false` são perfeitamente identificados como "Aguardando Pagamento" nos relatórios e filtros do sistema.

### Arquivos Modificados
- `pbi-scraper/extractor.js`: Preservação do status `Desistente` antes de aplicar fallbacks de data de cancelamento/contemplação.
- `pbi-scraper/scrapeConsultor.js`: Dedução e injeção do campo `"Tem Pagamento?"` a partir de `"2 Rel Carteira.Últ.Pagto Parcela"`.
- `pbi-scraper/extractorConsultor.js`: Dedução e injeção do campo `"Tem Pagamento?"` para extrações diretas HTTP POST do Consultor.
- `SalesApp.Api/appsettings.json`: Adicionados aliases de `Desistente` e mapeamentos de `HasPayment` e `LastPaymentDate` em `ScrapeImportMappings`.
- `SalesApp.Api/Services/ImportExecutionService.cs`: Fallback de leitura de `LastPaymentDate` / `"2 Rel Carteira.Últ.Pagto Parcela"` para atribuição de `HasPayment`.
- `SalesApp.IntegrationTests/appsettings.json`: Sincronização dos mapeamentos canônicos e de scrape no ambiente de testes.
- `SalesApp.IntegrationTests/TestStartup.cs`: Registro de injeção de dependência para `ScrapeImportOptions`.
- `SalesApp.IntegrationTests/Imports/ScrapeImportValidationAndDecompositionTests.cs`: Testes de integração cobrindo mapeamento Geral e Consultor para `Desistente` e `HasPayment`.


## Visualização de Contratos de Usuários Inativos e Preferência no Formulário de Contratos

Garante que contratos fechados por usuários que foram desativados continuem visíveis na tela de Gerenciamento de Contratos (`#/contracts`) para administradores e superadministradores, preservando estritamente a árvore hierárquica (`ParentUserId`). Além disso, ajusta o formulário de contratos (`ContractForm`) para respeitar a preferência de exibição de inativos nas configurações do usuário.

### Comportamento e Regras
- **Inclusão de Usuários Inativos no Escopo de Hierarquia (`UserScopeService`)**:
  - Removido o filtro `Where(u => u.IsActive)` da query de links hierárquicos em `UserScopeService.GetContractScopeAsync`.
  - Usuários desativados agora são incluídos na travessia BFS de liderados (`AllowedUserIds`), garantindo que administradores mantenham a visibilidade histórica dos contratos realizados por membros de sua equipe mesmo após sua desativação.
  - O isolamento hierárquico é estritamente mantido: usuários inativos fora da rede do administrador continuam invisíveis para ele.
- **Respeito às Preferências no Dropdown de Vendedor (`ContractForm`)**:
  - O formulário de criação/edição de contratos agora consulta as preferências do usuário logado (`IncludeInactiveUsersInFilter`).
  - Se a preferência estiver ativa, o seletor de vendedor exibe tanto usuários ativos quanto inativos; se desativada, exibe apenas os usuários ativos.
  - Ao editar um contrato pré-existente cujo vendedor esteja desativado, o vendedor continua selecionado e visível no formulário independentemente da preferência.

### Arquivos Modificados
- `SalesApp.Api/Services/UserScopeService.cs`: Inclusão de usuários inativos na construção do grafo BFS de escopo hierárquico.
- `SalesApp.Tests/Services/UserScopeServiceTests.cs`: Teste unitário para validar que subordinado inativo é incluído em `AllowedUserIds`.
- `SalesApp.Tests/ContractRepositoryTests.cs`: Teste unitário validando que contratos de usuários inativos no escopo são retornados em `GetAllAsync`.
- `client/sales-dash/src/components/ContractForm.tsx`: Consulta e aplicação da preferência `IncludeInactiveUsersInFilter` no carregamento e filtragem de vendedores.
- `client/sales-dash/src/components/ContractForm.test.tsx`: Testes unitários para o comportamento do formulário com vendedores ativos e inativos.
- `client/e2e-test/e2e/delete_user_migration.spec.ts`: Teste E2E cobrindo a permanência da visibilidade dos contratos após a desativação do liderado pelo admin.
- `client/e2e-test/e2e/inactive_user_contracts_visibility.spec.ts`: Suíte de testes E2E dedicada validando escopo de admin sobre inativos, isolamento de outras redes, visão global do superadmin e toggle de preferências no `ContractForm`.
- `client/e2e-test/playwright.config.ts`: Registro do novo arquivo de teste no projeto `tear-3a-hierarchy`.

---

Habilita a exibição da barra de rolagem (scrollbar) ao passar o cursor sobre as listas de "Usuários Disponíveis" e "Membros da Equipe" no modal de gerenciamento de membros da equipe (`TeamMembersModal`), permitindo identificar visualmente e rolar pelo conteúdo além do scroll via roda do mouse/trackpad.

### Comportamento e Regras
- **Visibilidade Sob Demanda (`type="hover"`)**:
  - A scrollbar permanece oculta por padrão para preservar o design limpo do modal e torna-se visível automaticamente assim que o usuário passa o mouse sobre a lista correspondente ("Usuários Disponíveis" ou "Membros da Equipe").
  - Mantém o estilo visual nativo do Mantine sem deslocamento ou reserva de espaço desnecessária (`offsetScrollbars`), garantindo consistência visual.

### Arquivos Modificados
- `client/sales-dash/src/components/TeamMembersModal.tsx`: Atualização de ambos os componentes `<ScrollArea>` para `type="hover"`.

---

## Visualização de Contratos por Equipe com Histórico e Cache de Candidatos a Filtro de Usuários

Garante que administradores possam visualizar contratos gerados em suas equipes mesmo quando o consultor responsável migrou de equipe (passou a pertencer a outra rede fora da hierarquia do administrador), respeitando as datas de transição de equipe (`UserTeams`). Além disso, implementa um novo endpoint de candidatos a filtro de usuários (`GET /api/users/filter-candidates`) com cache em memória React (TTL de 30 minutos) e carregamento lazy/não-bloqueante na tela de Contratos.

### Comportamento e Regras
- **Preservação de Escopo de Contratos por Equipe (`UserScopeService` e `ContractRepository`)**:
  - `UserScopeService` mapeia agora todas as equipes ativas vinculadas à rede do administrador (`AllowedTeamIds`), incluindo equipes pertencentes ao admin ou aos seus subordinados na hierarquia.
  - No `ContractRepository.BuildFilteredQuery`, a cláusula de escopo permite contratos realizados por usuários durante o período de permanência em equipes sob o escopo do admin (`UserTeams.StartDate` e `UserTeams.EndDate`), mesmo que o usuário não faça mais parte da hierarquia atual de liderados diretos/indiretos do admin.
  - Ao filtrar por equipe (`teamIds`), os contratos realizados na respectiva equipe durante o mandato do consultor continuam visíveis e computados normalmente.
  - Para o Superadmin, o comportamento permanece irrestrito (`scope.IsGlobal == true`).
- **Endpoint Dedicado de Usuários Candidatos a Filtro (`GET /api/users/filter-candidates`)**:
  - Retorna uma lista otimizada (`UserFilterCandidateDto`) contendo os usuários relevantes para o filtro de usuários na tela de contratos:
    - **Superadmin**: Todos os usuários cadastrados no sistema.
    - **Admin**: Usuários na hierarquia do admin (descendentes) somados aos usuários que possuem contratos gerados em qualquer equipe da rede do admin (mesmo que tenham sido transferidos).
- **Cache Local de Filtros em Memória React (`ReferenceDataContext` e `ContractsPage`)**:
  - `fetchContractFilterUsers` armazena os dados em memória React com TTL de 30 minutos, evitando chamadas repetitivas e demoradas à API em navegações.
  - Carregamento assíncrono em background (lazy): a tela de contratos carrega e exibe a tabela imediatamente sem esperar o carregamento da lista de usuários.
  - Respeito à preferência de usuários desativados (`includeInactiveUsersInFilter`), filtrando dinamicamente na interface sem necessidade de refazer requisições de rede.

### Arquivos Modificados
- `SalesApp.Api/Models/UserScopeContext.cs`: Adicionada propriedade `AllowedTeamIds`.
- `SalesApp.Api/Services/UserScopeService.cs`: População de `AllowedTeamIds` com as equipes sob a hierarquia do admin.
- `SalesApp.Api/Repositories/ContractRepository.cs`: Atualização do filtro de escopo para aceitar contratos vinculados a `AllowedTeamIds` no período de vigência de equipe.
- `SalesApp.Api/DTOs/UserFilterCandidateDto.cs`: DTO leve para candidatos a filtro de usuários.
- `SalesApp.Api/Controllers/UsersController.cs`: Injeção de `IUserScopeService` e criação do endpoint `GET /api/users/filter-candidates`.
- `SalesApp.Tests/Services/UserScopeServiceTests.cs`: Teste unitário para verificação de `AllowedTeamIds`.
- `SalesApp.Tests/ContractRepositoryTests.cs`: Teste unitário validando a visualização de contratos de consultores que migraram para outra equipe.
- `client/sales-dash/src/services/contractService.ts`: Função `getFilterCandidateUsers`.
- `client/sales-dash/src/contexts/ReferenceDataContext.tsx`: Adicionados `contractFilterUsers`, `fetchContractFilterUsers` (TTL 30 min) e `invalidateContractFilterUsers`.
- `client/sales-dash/src/components/ContractsPage.tsx`: Carregamento lazy de usuários via `fetchContractFilterUsers` e filtragem dinâmica de inativos.

---

## Visualização Global de Usuários no Calendário de Equipe para Superadmin

Permite que usuários com perfil **Superadmin** visualizem e gerenciem **todos os usuários ativos** da plataforma no Calendário de Equipes (`#/teams/calendar`), independentemente do nível de profundidade na árvore de hierarquia organizacional ou da ausência de supervisor vinculado.

### Comportamento e Regras
- **Escopo Completo para Superadmin no Backend (`GET /api/teams/calendar`)**:
  - Quando a requisição é realizada por um Superadmin (`role_id == 1`), o sistema não mais restringe o retorno estritamente aos nós entre os níveis 1 e 3 abaixo da raiz.
  - A API mapeia toda a árvore organizacional via BFS a partir de todas as raízes detectadas, atribuindo `HierarchyLevel = 0` para usuários raiz/sem superior direto, e calculando o nível correspondente para todos os níveis descendentes (incluindo níveis 4 ou superiores).
  - Todos os usuários ativos cadastrados no sistema são retornados, juntamente com seus históricos de equipe e contratos associados.
- **Isolamento de Escopo para Administradores Comuns**:
  - Usuários com perfil de **Admin** comum (`role_id == 2`) continuam com a restrição de segurança e escopo vigente, visualizando somente seus liderados diretos de níveis 1 a 3.
- **Interface e Experiência do Usuário (`TeamCalendarPage.tsx`)**:
  - **Lista Contínua**: Para o Superadmin, a lista de usuários é exibida de forma contínua e unificada, sem divisórias rígidas de "Nível 1, 2, 3".
  - **Badge "Raiz"**: Usuários situados no topo da hierarquia ou sem supervisor direto recebem o badge com a identificação `"Raiz"` (com destaque em cor teal) em vez de "Nível X", tanto no card da lista quanto no cabeçalho de detalhes do membro selecionado. Usuários em outros níveis exibem `"Nível X"`.
  - **Filtro Dinâmico de Nível**: O seletor `SegmentedControl` adapta suas opções dinamicamente para o Superadmin, apresentando `Todos`, `Raiz` (caso haja) e cada nível efetivamente presente na base, mantendo "Todos" selecionado por padrão.
  - Para perfis não-superadmin, a interface mantém a estrutura original agrupada por blocos `Nível 1`, `Nível 2` e `Nível 3`.

### Arquivos Modificados
- `SalesApp.Api/Controllers/TeamsController.cs`: Atualização do método `GetTeamCalendar` para retornar todos os usuários ativos e calcular níveis sem corte em profundidade 3 para o Superadmin.
- `SalesApp.IntegrationTests/Users/TeamCalendarIntegrationTests.cs`: Atualização de asserções e adição de novo teste de integração cobrindo usuários raiz (nível 0) e níveis profundos para o Superadmin.
- `client/sales-dash/src/components/TeamCalendarPage.tsx`: Integração com `useCurrentUser`, renderização contínua para Superadmin, badges dinâmicos com "Raiz" e opções dinâmicas no seletor de níveis.

---

## Exportação em XLSX no Detalhamento dos Usuários de Licenciamento

Substitui o download em formato CSV por geração e download de planilha Excel nativa (`.xlsx`) no botão "Exportar Planilha" da seção "Detalhamento dos Usuários" na página `#/monitoring/licensing`.

### Comportamento e Regras
- **Formato Excel Nativo (.xlsx)**:
  - O download é gerado pelo backend via `EPPlus` (`ExcelPackage`) e devolvido com o Content-Type `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`.
  - O arquivo é nomeado dinamicamente de acordo com o período selecionado: `licenciamento-[mês]-[ano].xlsx`.
  - A planilha possui estilização de cabeçalho (fonte em negrito, fundo cinza claro `#F3F4F6`, borda inferior sutil) e ajuste automático de largura das colunas (`AutoFitColumns`).
- **Colunas Exportadas**:
  - `Nome`, `Email`, `Cargo`, `Equipe`, `Dias Ativos no Mês`, `Status Licenciamento`.
- **Escopo dos Dados**:
  - Exporta todos os usuários do mês selecionado respeitando o parâmetro de dias mínimos ativos (`minimumDays`).
- **Feedback Visual na Interface**:
  - O botão "Exportar Planilha" exibe estado de carregamento (`loading={exportingXlsx}`) durante a requisição e geração do arquivo.

### Arquivos Modificados
- `SalesApp.Api/Controllers/MonitoringController.cs`: Adição do endpoint `GET /api/monitoring/licensing/export-xlsx` com permissão `system:superadmin`.
- `SalesApp.IntegrationTests/Contracts/MonitoringTests.cs`: Teste de integração validando o endpoint de exportação XLSX.
- `client/sales-dash/src/services/contractService.ts`: Adição da função `exportLicensingXlsx`.
- `client/sales-dash/src/components/Monitoring/LicensingPage.tsx`: Substituição de `handleExportCSV` por `handleExportXLSX` e adição de feedback visual no botão de exportação.

---


Permite aos administradores definirem de forma granular e visual para cada credencial cadastrada se o robô de extração de dados executará no ambiente local da VPS ou remotamente na nuvem gerenciada da AWS via Fargate Spot. Em ambos os cenários, o processo de importação dos dados para o banco de dados é sempre executado localmente pela própria API .NET na VPS.

### Comportamento e Regras
- **Worker Local (Servidor VPS — `outputMode: "direct"`)**:
  - A API encaminha a ordem de scraping diretamente ao container local `pbi-scraper` via HTTP.
  - O Chromium roda localmente na VPS, grava o CSV no diretório compartilhado e a API importa os dados diretamente ao concluir.
  - Ideal para ambientes de teste, desenvolvimento local ou servidores com folga de recursos.
- **Worker Remoto (Nuvem AWS Fargate Spot — `outputMode: "sqs"`)**:
  - A API .NET criptografa as credenciais usando o algoritmo seguro AES-256-GCM (`ScraperCredentialEncryption.cs`) com a chave `SCRAPER_ENCRYPTION_KEY`.
  - Enfileira o payload do job diretamente na fila de entrada da AWS (`SQS_JOBS_QUEUE_URL`) via `IAmazonSQS`.
  - Dispara uma requisição HTTP para a Lambda Launcher (`SCRAPER_LAUNCHER_LAMBDA_URL`), que inicia sob demanda uma tarefa ECS Fargate Spot na subnet pública padrão (`assignPublicIp: ENABLED`).
  - O container local `pbi-scraper` na VPS não é acionado, liberando 100% de CPU e RAM no servidor durante a extração.
  - O Fargate sobe na nuvem, processa o scrape no AVA PRO, salva o CSV no Amazon S3 e envia notificação para a fila de resultados `SQS_RESULTS_QUEUE_URL`.
  - O `SqsResultBackgroundConsumerService` nativo na API .NET consome o resultado, faz o download do CSV do S3 e grava os contratos no SQLite local.
- **Interface e Experiência do Usuário (`ScrapeDashboard.tsx`)**:
  - Campo "Tipo de Worker de Extração" no modal com opções explícitas: `🖥 Local (Servidor VPS)` e `☁ Remoto (AWS Fargate Spot)`.
  - Badges na listagem de credenciais diferenciando claramente os modos: `Local (VPS)` (cinza) e `Remoto (Fargate)` (violeta).

---

## Agendamento por Horário Específico (Fuso de Brasília) e Worker Remoto Padrão

Permite configurar a periodicidade e horários fixos de extração automática para cada conta cadastrada no modal de Scrape, com execução autônoma através de um hosted service no backend (`ScrapeSchedulerService`) sincronizado com o fuso horário oficial de Brasília (`America/Sao_Paulo` / UTC-3). Adicionalmente, novas contas agora vêm com o modo de extração `Remoto (AWS Fargate Spot)` pré-selecionado por padrão.

### Comportamento e Regras
- **Worker Remoto Padrão para Novas Contas**:
  - Ao abrir o modal "Nova Conta", o campo *Tipo de Worker de Extração* vem pré-selecionado como `☁ Remoto (AWS Fargate Spot)` (`outputMode: 'sqs'`).
  - Contas existentes preservam as configurações salvas anteriormente.
- **Agendamento por Horário Fixo no Fuso de Brasília (`ScheduleMode`, `ScheduleTimes`, `ScheduleIntervalHours`)**:
  - **Modo Diário (`daily`)**: Permite cadastrar múltiplos horários específicos ao longo do dia (ex: `08:00`, `14:30`, `20:00`). O backend avalia o fuso horário `America/Sao_Paulo` a cada 60s, executa no horário programado com janela de tolerância de 15 minutos e previne execuções duplicadas no mesmo slot.
  - **Modo Semanal (`weekly`)**: Permite escolher o dia da semana (Segunda a Domingo) e os horários de execução naquele dia.
  - **Modo Intervalo Recorrente (`interval`)**: Mantém a opção de intervalo a cada N horas (1h, 3h, 6h, 12h, 24h, 48h ou 168h).
  - **Modo Desativado (`disabled`)**: Execuções ocorrem apenas sob demanda manual.
- **Hosted Service de Agendamento (`ScrapeSchedulerService.cs`)**:
  - Avaliação pura e determinística (`EvaluateSchedule`) isolada de side-effects.
  - Dispara requisições apenas para contas ativas (`IsEnabled == true`) e sem trava de erro de credencial (`CredentialStatus != "wrong-password"`).
  - Atualiza `LastTriggeredAt` imediatamente no banco para controle de idempotência.
- **Interface e Experiência do Usuário (`ScrapeDashboard.tsx`)**:
  - Segmented control intuitivo no modal permitindo alternar entre Desativada, Diária (Horários), Semanal e Intervalo.
  - Seletor de horas (00-23) e minutos (00-55) com adição dinâmica de tags de horários removíveis com `X`.
  - Badges informativos na listagem com tooltips detalhando os horários de Brasília agendados.

---

## Consumo Automático de Resultados SQS/S3 em Background e Opção no Modal de Scrape

Permite ao backend .NET monitorar de forma contínua e assíncrona a fila SQS de resultados (`SQS_RESULTS_QUEUE_URL`) através de um Hosted Service dedicado (`SqsResultBackgroundConsumerService`), realizando o download automático dos arquivos CSV/XLSX gerados pelos scrapers no Amazon S3 e efetuando a importação direta de contratos sem requerer ação manual no painel administrativo. A funcionalidade também disponibiliza a opção configurável "Importar SQS automaticamente no backend" no modal de criação e edição de contas (`ScrapeDashboard.tsx`).

### Comportamento e Regras
- **Consumidor em Background (`SqsResultBackgroundConsumerService.cs`)**:
  - Implementa `BackgroundService` com long-polling (janela de 20 segundos) na fila AWS SQS configurada (`SQS_RESULTS_QUEUE_URL` / `SQS_QUEUE_URL`).
  - Pode ser ativado/desativado via configuração `AWS:EnableSqsBackgroundConsumer` no `appsettings.json` ou variável de ambiente.
  - Ao receber mensagens contendo metadados de conclusão (`s3Bucket`, `s3Key`, `userId`, `jobId`, `runId`, `matricula`):
    - Verifica se a conta correspondente tem `AutoImportSqs` habilitado (padrão: `true`). Caso esteja desabilitado, mantém a mensagem na fila para processamento manual.
    - Aciona `IScrapeImportService.AutoImportFromS3Async(s3Bucket, s3Key, userId)`.
    - Em caso de sucesso, deleta a mensagem da fila SQS via `DeleteMessageAsync` e atualiza o log de execução no DynamoDB com status `Succeeded`.
    - Em caso de erro na importação, registra log detalhado com as falhas, atualiza o job para `Failed` no DynamoDB e mantém a mensagem na fila para análise ou retry.
- **Interface e Configuração no Modal (`ScrapeDashboard.tsx`)**:
  - Ao selecionar a opção de destino "Fila AWS SQS / S3 (Worker Local)", é exibido o checkbox "Importar SQS automaticamente no backend" com valor padrão marcado (`true`).
  - A listagem de contas exibe badges atualizados refletindo o status da fila (`SQS / S3 (Auto)` ou `SQS / S3 (Manual)`).
- **Persistência no Banco de Dados (.NET / EF Core)**:
  - Adicionada a coluna `AutoImportSqs` (tipo booleano, padrão `true`) na tabela `ScrapeConfigs` via migration EF Core `20260921153000_AddScrapeConfigAutoImportSqs`.
  - Mapeamento e serialização atualizados em `ScrapeConfigDto`, `ScrapeConfigRequest` e `ScrapeController`.
- **Compatibilidade com Painel Administrativo**:
  - O painel `/admin-tools/sqs-queue` permanece 100% operacional para monitorar estatísticas das filas, inspecionar mensagens pendentes, forçar processamento manual sob demanda ou descartar mensagens.

---

## Opções Avançadas de Importação e Atualização no Scrape (Accordion & Matching Rules)

Permite aos usuários configurarem regras customizadas de importação e atualização de contratos ao criar ou editar credenciais de extração automática (`ScrapeConfig`). A interface disponibiliza uma seção recolhível em Accordion ("Opções Avançadas") com 6 opções com padrões pré-definidos de importação.

### Comportamento e Regras
- **Interface Mantine com Accordion no Modal (`ScrapeDashboard.tsx`)**:
  - Seção expansível `<Accordion>` com cabeçalho "Opções Avançadas" e ícone de engrenagem.
  - Subtítulo "Opções de Importação:" e 6 checkboxes de controle com seus respectivos valores padrões:
    - `skipMissingContractNumber`: Pular linhas sem número de contrato (útil para arquivos com subtotais ou lixo) — **Padrão: Marcado (`true`)**
    - `allowAutoCreateGroups`: Permitir criação automática de grupos — **Padrão: Marcado (`true`)**
    - `allowAutoCreatePVs`: Permitir criação automática de PV — **Padrão: Marcado (`true`)**
    - `updateMatriculaOnExisting`: Atualizar matrícula em contratos existentes — **Padrão: Desmarcado (`false`)**
    - `updateTotalAmountOnExisting`: Atualizar valor total em contratos existentes — **Padrão: Marcado (`true`)**
    - `updateStartDateOnExisting`: Atualizar data do contrato — **Padrão: Marcado (`true`)**
  - Ao editar uma conta existente, o formulário inicializa os checkboxes com os valores previamente salvos no banco.
- **Persistência no Backend (.NET / SQLite / EF Core)**:
  - Adicionadas 6 colunas booleanas à tabela `ScrapeConfigs` através da migration `20260921140000_AddScrapeConfigImportOptions`.
  - Atualização dos DTOs `ScrapeConfigDto` e `ScrapeConfigRequest` para suportar leitura e gravação das opções.
- **Execução da Importação com Respeito às Opções (`ScrapeImportService.cs`)**:
  - Tanto no fluxo de auto-import direto quanto na importação de arquivos do S3, o serviço recupera a configuração da conta e aciona `ExecuteContractDashboardImportAsync` repassando os 6 parâmetros booleanos.

---

## Worker Fargate-Ready de Scraping com SQS Long-Polling, Criptografia AES-256-GCM e Auto Shutdown

Worker autônomo desacoplado (`pbi-scraper/worker.js`) preparado para execução local via Docker e deploy no AWS ECS Fargate Spot. Executa long-polling na fila SQS de Jobs (`hdev-sales-scrape-jobs`), descriptografa a senha protegida com AES-256-GCM, executa o scraping (Geral ou Consultor), envia o CSV resultante para o Amazon S3 com expiração de 1 dia, publica a notificação de conclusão na fila SQS de Resultados (`hdev-sales-dash`), e desliga automaticamente (scale-to-zero) após 5 minutos de inatividade sem processamento.

### Comportamento e Regras
- **Topologia de Duas Filas SQS**:
  - `SQS_JOBS_QUEUE_URL`: Fila de entrada contendo as ordens de scrape enfileiradas (`hdev-sales-scrape-jobs`).
  - `SQS_RESULTS_QUEUE_URL`: Fila de saída onde o worker publica o resultado com ponteiro do S3 (`hdev-sales-dash`).
- **Segurança e Criptografia**:
  - A matrícula trafega em texto plano no payload para identificação.
  - A senha trafega criptografada com `AES-256-GCM` (`encryptedPassword`, `passwordIv`, `passwordAuthTag`), decodificada em memória através da chave simétrica de 32 bytes `SCRAPER_ENCRYPTION_KEY`.
- **Pipeline de Saída**:
  - Upload automático do CSV gerado para `s3://${SCRAPE_S3_BUCKET}/${SCRAPE_S3_PREFIX}${fileName}` com cabeçalho de expiração de 1 dia (`Expires`).
  - Publicação de evento de conclusão na fila de resultados com metadados: `jobId`, `runId`, `userId`, `s3Bucket`, `s3Key`, `rowCount`, `matricula`, `store`, `scrapeDate`, `scrapeType`, `status`, `timestamp`.
  - Exclusão da mensagem da fila de jobs após sucesso ou falha definitiva de autenticação.
- **Ciclo de Vida com Timeout de 5 Minutos (Idle Lifetime)**:
  - Ao iniciar, o worker registra um deadline de inatividade (`Date.now() + IDLE_TIMEOUT_MS`, padrão 300.000 ms / 5 minutos).
  - Cada mensagem processada com sucesso renova o deadline por mais 5 minutos.
  - Se a fila estiver vazia por 5 minutos consecutivos e não houver processamento em andamento, o processo finaliza com `exit(0)`, encerrando a task do Fargate sem custo residual.
  - `SCALE_TO_ZERO=false` desativa o shutdown automático para ambiente de desenvolvimento local.
- **Ferramentas de Teste e Docker**:
  - Script CLI `push-job.js` (`npm run push:job`) para enviar mensagens com payload estruturado e senha criptografada para a fila SQS real ou mock local.
  - Serviço `pbi-worker` registrado no `docker-compose.yml` sob profile `worker` (`docker compose --profile worker up pbi-worker`).

---

Permite ao sistema, de forma configurável por conta (`ScrapeConfig.OutputMode`), enviar os arquivos CSV extraídos diretamente para um bucket Amazon S3 e enfileirar notificações em uma fila AWS SQS (`salesapp-scrape-results`). O usuário pode optar entre o fluxo local direto (importação automática pelo container da API) ou a ingestão assíncrona descentralizada (via worker local standalone ou painel administrativo de gestão de fila).

### Comportamento e Regras
- **Seletor de Modo de Saída (OutputMode)**:
  - No modal de criação/edição de contas PowerBI (`ScrapeDashboard.tsx`), foi adicionado o controle `Destino dos Resultados`:
    - `direct` (**Importação Direta - Padrão**): o CSV é salvo no volume compartilhado e a API efetua o auto-import imediato ao concluir.
    - `sqs` (**Fila AWS SQS / S3**): o scraper faz o upload do CSV para o bucket S3 (prefixo `scrape-results/`) e publica uma notificação contendo os metadados na fila SQS da Amazon.
  - A tabela de contas exibe badges informativos: `Geral` ou `Consultor` junto a `Direto` ou `SQS / S3`.
- **Persistência no Backend (.NET)**:
  - Propriedade `OutputMode` (padrão `"direct"`, tamanho 20) adicionada à entidade `ScrapeConfig`, aos DTOs de configuração e snapshot do EF Core.
  - Migration EF Core criada (`20260917120000_AddScrapeConfigOutputMode`).
  - O `ScrapeOrchestrator` repassa o modo para o `PbiScraperClient`, e ao receber o callback de conclusão no modo `sqs`, registra o job com status `AwaitingImport` sem disparar a importação local síncrona.
- **Upload S3 e Notificação SQS no `pbi-scraper`**:
  - Módulos `s3Uploader.js` e `sqsPublisher.js` utilizando o SDK oficial `@aws-sdk/client-s3` e `@aws-sdk/client-sqs`.
  - Ao finalizar com sucesso no modo `sqs`, o arquivo CSV é transmitido para `s3://${SCRAPE_S3_BUCKET}/${SCRAPE_S3_PREFIX}${fileName}` e a notificação é enviada para `SQS_QUEUE_URL`.
  - O payload SQS inclui `jobId`, `runId`, `userId`, `s3Bucket`, `s3Key`, `rowCount`, `matricula`, `store`, `scrapeDate`, `durationFormatted` e `completedAt`.
- **Worker Local Standalone (`sqs-worker/`)**:
  - Novo projeto Node.js independente na pasta `sqs-worker/` com `.env.example`, `package.json`, `README.md` e `index.js`.
  - Executa long-polling na fila AWS SQS (janela de 20s, visibilidade configurável).
  - Ao receber a mensagem, aciona o endpoint `POST /api/scrape/import-from-s3` da API local informando `s3Bucket` e `s3Key`.
  - Em caso de sucesso (HTTP 200), remove a mensagem da fila SQS via `DeleteMessageCommand`. Em caso de erro, mantém a mensagem para retry automático após o visibility timeout.
- **Painel Administrativo da Fila em Ferramentas Admin (`#/admin-tools/sqs-queue`)**:
  - Endpoint `GET /api/admin/sqs/stats`: exibe total de mensagens na fila, mensagens em processamento (in-flight) e idade da mensagem mais antiga.
  - Endpoint `GET /api/admin/sqs/messages`: permite visualizar (peek) as mensagens pendentes na fila sem removê-las prematuramente.
  - Endpoint `POST /api/admin/sqs/messages/process`: importa manualmente sob demanda qualquer mensagem da fila baixando o CSV do S3 e deletando da fila após o sucesso.
  - Endpoint `DELETE /api/admin/sqs/messages`: descarta mensagens inválidas ou indesejadas da fila.
  - Nova página `SqsQueuePanel.tsx` e item no menu lateral em *Ferramentas Admin* acessível para superadmin.

---

## Integração do Scrape Consultor ao Sistema Principal, Seletor de Tipo e Mapeamento de Contratos

Integração de ponta a ponta da modalidade de extração direta do dashboard **Consultor** (`extractorConsultor.js`) ao sistema principal (microsserviço `pbi-scraper`, API .NET e Frontend React), permitindo configurar e alternar o tipo de scraping por conta e mapeando os dados extraídos diretamente para a entidade `Contract`.

### Comportamento e Regras
- **Seletor de Tipo na UX (React / Mantine)**:
  - No modal de cadastro e edição de contas PowerBI (`ScrapeDashboard.tsx`), inclusão de um componente `SegmentedControl` permitindo escolher entre:
    - `geral`: **Relatório Geral (Loja/PV)** — fluxo padrão de extração por loja.
    - `consultor`: **Relatório Consultor (Individual)** — fluxo direto e rápido via API dedicada PowerBI, focado na carteira de contratos da matrícula.
  - A coluna de seleção de unidade (Store) é desabilitada de forma inteligente no modo Consultor, já que o relatório é específico da matrícula.
  - A listagem de contas configuradas agora exibe um `Badge` indicando o tipo configurado da conta (`Geral` em azul ou `Consultor` em violeta).
  - O disparo da extração repassa o tipo configurado para o job.
- **Persistência e Orquestração (.NET Backend)**:
  - Adicionado o campo `ScrapeType` (com valor padrão `"geral"`) na entidade `ScrapeConfig`, `ScrapeConfigDto`, `ScrapeConfigRequest` e `TriggerScrapeJobRequest`.
  - Migration EF Core criada (`AddScrapeConfigScrapeType`) adicionando a coluna na tabela `ScrapeConfigs`.
  - O `ScrapeOrchestrator` e o `PbiScraperClient` repassam `ScrapeType` para o payload do job enviado ao `pbi-scraper`.
- **Roteamento de Execução (pbi-scraper)**:
  - No servidor Express (`server.js`) e no Worker SQS/local (`worker.js` / `scrape.js`), o parâmetro `scrapeType` é validado e roteado:
    - Se `scrapeType === 'consultor'`, dispara `scrapeConsultorDirect` com paginação automática via `RestartTokens` HTTP, consolidando o CSV e salvando na pasta `outputs/`.
    - No modo consultor, o campo `store` deixa de ser obrigatório na validação inicial da requisição.
    - O caminho relativo do CSV gerado é enviado no callback para a API .NET.
- **Mapeamento de Colunas para a Entidade `Contract`**:
  - Atualização do dicionário `ScrapeImportMappings` em `SalesApp.Api/appsettings.json` com as colunas do relatório Consultor:
    - `"Sum(2 Rel Carteira.n_contrato)"` ➡️ `ContractNumber`
    - `"Sum(2 Rel Carteira.R$ Bem Venda)"` e `"2 Rel Carteira.Descrição"` ➡️ `TotalAmount`
    - `"2 Rel Carteira.Data.Venda"` ➡️ `SaleStartDate`
    - `"2 Rel Carteira.Grupo"` ➡️ `GroupId`
    - `"Sum(2 Rel Carteira.Cota)"` ➡️ `Quota`
    - `"2 Rel Carteira.Consorciado"` ➡️ `CustomerName`
    - `"2 Rel Carteira.Cod.Comissionado"` ➡️ `MatriculaNumber`
    - `"2 Rel Carteira.Definição.Situação"` ➡️ `Status`
    - `"2 Rel Carteira.Cod.Ponto de Venda"` ➡️ `PvId`
    - `"2 Rel Carteira.Ponto de Venda"` ➡️ `PvName`
    - `"Sum(2 Rel Carteira.Versão)"` ➡️ `Version`
    - `"2 Rel Carteira.Bem"` ➡️ `Category`
  - Inclusão dos termos `"Contemplado"` e `"CONTEMPLADO"` no grupo de status `Active` em `ContractStatusMappings`.

### Arquivos Alterados
- `SalesApp.Api/appsettings.json`: mapeamentos de colunas do relatório Consultor e status Contemplado.
- `SalesApp.Api/Models/ScrapeConfig.cs`: propriedade `ScrapeType`.
- `SalesApp.Api/Migrations/20260916180000_AddScrapeConfigScrapeType.cs`: migration EF Core.
- `SalesApp.Api/Controllers/ScrapeController.cs`: suporte a `ScrapeType` nos DTOs, cadastro e disparo de jobs.
- `SalesApp.Api/Services/ScrapeOrchestrator.cs` & `Services/PbiScraperClient.cs`: propagação do parâmetro de tipo de scraping.
- `pbi-scraper/scrape.js`: suporte a `scrapeType` em `runScrapeJob`.
- `pbi-scraper/server.js`: validação e execução dedicada para `consultor` na rota `/jobs`.
- `pbi-scraper/worker.js`: propagação de `scrapeType` no processamento de mensagens.
- `pbi-scraper/extractorConsultor.js`: inclusão de `csv` e `rows` no objeto retornado por `scrapeConsultorDirect`.
- `client/sales-dash/src/services/scrapeService.ts`: adição de `scrapeType` nas interfaces e método de disparo.
- `client/sales-dash/src/components/Scrape/ScrapeDashboard.tsx`: componente de switch no modal e coluna/badge de tipo na tabela.

---

## Correção e Resiliência na Decodificação DSR de 64 bits (PowerBI Scraper)

Aprimoramento crítico e unificação dos parsers DSR (`parseDSR`) nos módulos de scraping (`scrapeConsultor.js` e `extractor.js`) para garantir a extração fidedigna e completa de todas as linhas e colunas dos relatórios do PowerBI, corrigindo a perda de linhas baseline e campos repetidos (`Cod.Ponto de Venda`, `Ponto de Venda`, `Comissionado`, etc.).

### Comportamento e Regras
- **Decodificação de Linhas Baseline com Schema (`entry.S`)**:
  - Elimina o descarte prematuro (`continue`) quando o PowerBI envia o schema estrutural (`entry.S`) acompanhado dos dados completos da primeira linha em `entry.C` e máscara de nulos em `entry.Ø`.
  - Processa a linha inicial em sua integridade e popula o buffer de repetição `prev` com os valores resolvidos para todas as colunas.
- **Propagação Precisa de Colunas Repetidas (`R`) e Nulos Explícitos (`Ø`)**:
  - Operações bitwise de 64 bits (`BigInt`) em `R` e `Ø` garantem que colunas repetidas (como ponto de venda e comissionado) herdem os valores imediatamente anteriores sem propagar valores nulos indesejados.
- **Preservação de Estado entre Páginas (`paginationContext`)**:
  - No scraping direto com paginação (`RestartTokens` via HTTP POST em `extractorConsultor.js`), o parser aceita um contexto de paginação (`paginationContext`) preservando o buffer `prev` e `schemaRow` entre requisições consecutivas.
  - Elimina lacunas e perda de atributos contextuais nas transições de página (a cada ~500 registros).
- **Consistência entre Scrapers**:
  - Atualização síncrona de `parseDSR` em `scrapeConsultor.js` e `extractor.js`, mantendo compatibilidade com as regras de sanitização de datas, fallback de produção analítica e status.

### Arquivos Alterados
- `pbi-scraper/scrapeConsultor.js`: suporte a baseline em `entry.S`, bitmask BigInt de 64 bits e parâmetro `context`.
- `pbi-scraper/extractor.js`: eliminação de truncamento de 32 bits (`R >> pos`), suporte a `entry.Ø`, baseline e exportação de `parseDSR`.
- `pbi-scraper/extractorConsultor.js`: passagem de `paginationContext` no loop de paginação.
- `pbi-scraper/test-extractorConsultor.js`: testes unitários automatizados validando linhas baseline, repetição de bits e continuidade entre páginas.

---

## Scrape Tipo "Consultor" com Rolagem Contínua e Captura de Queries (pbi-scraper)

Modalidade especializada e independente de scraping implementada no microsserviço Node (`pbi-scraper`). Em vez de navegar no fluxo padrão da visualização "Geral", este fluxo acessa a visualização "Consultor", posiciona o mouse no centro exato da tela e dispara eventos periódicos de scrolldown, interceptando e consolidando todas as respostas da rota de dados do PowerBI (`.../workloads/QES/QueryExecutionService/automatic/public/query`).

### Comportamento e Regras
- **Isolamento Total**:
  - Implementado em módulo dedicado (`pbi-scraper/scrapeConsultor.js`) e CLI de testes (`pbi-scraper/test-scrape-consultor.js`).
  - Não altera o fluxo existente de scraping ("Geral") e não afeta o app principal.
- **Navegação e Seleção de Menu**:
  - Realiza login autenticado no AVA PRO (`https://avapro.ademicon.com.br/`).
  - No menu lateral do dashboard, localiza e clica especificamente no item **"Consultor"**.
- **Posicionamento e Scroll Periódico**:
  - Move o ponteiro do mouse para o centro exato da viewport (`width / 2`, `height / 2`).
  - Aplica rolagem contínua via `mouse.wheel` e injeção de scroll com intervalo de 2 segundos.
- **Critério de Término por Inatividade**:
  - Monitora continuamente as requisições bem-sucedidas em `/query`.
  - Encerra automaticamente a rolagem assim que transcorrerem **30 segundos consecutivos** sem qualquer nova resposta interceptada.
- **Decodificação DSR de 64 bits (BigInt) e Filtragem de Queries**:
  - A tabela do Consultor contém 55 colunas; utiliza operações bitwise de 64 bits (`BigInt`) para decodificar corretamente a máscara de repetição `R` e a máscara de nulos `Ø` do PowerBI, evitando truncamento em 32 bits e desalinhamento de colunas.
  - Ignora automaticamente consultas auxiliares com menos de 5 colunas (títulos e datas de atualização).
  - Sanitiza e formata todas as colunas de data/timestamp para o padrão `YYYY-MM-DD`.
- **Concatenação e Exportação Dupla com Métricas de Execução**:
  - Registra data/hora exatas de início e fim, bem como o tempo total de execução formatado (ex: `1m 45s`) e em segundos.
  - Consolida as queries em um arquivo **JSON** bruto com metadados de execução (`outputs/consultor_<matricula>_<timestamp>.json`).
  - Processa os dados DSR do PowerBI e gera um arquivo **CSV** unificado e deduplicado por cota/contrato (`outputs/consultor_<matricula>_<timestamp>.csv`).
- **Filtragem por Conjunto de Meses (`SCRAPE_DATES`)**:
  - Permite especificar um conjunto de meses (ex: `2024-06,2024-07`) via variável de ambiente `SCRAPE_DATES` ou 3º argumento na CLI.
  - Normaliza os valores de entrada e filtra os registros consolidados com base na coluna **`2 Rel Carteira.Data.Venda`**.
  - Metadados de meses filtrados e contagem antes/depois do filtro são gravados no JSON e exibidos no resumo final do terminal.
  - Gera arquivos identificados com os meses selecionados (ex: `consultor_<matricula>_2024-06_2024-07_<timestamp>.csv`).
- **Execução**:
  - Disparável diretamente via `npm run scrape:consultor` ou:
    ```bash
    SCRAPE_DATES="2024-06,2024-07" node test.js <matricula> <senha>
    # ou passando argumento:
    node test.js <matricula> <senha> 2024-06,2024-07
    ```
  - Padrão `headless: false` para visualização ao vivo, alternável facilmente para headless via `HEADLESS=true`.

---

## Automatic Start Date Discovery via 15-Month Scraper Probe

This feature automatically detects and populates `ScrapeConfig.DefaultStartMonth` when a user validates credentials (`Validar credenciais ao salvar` is on during `SaveConfig` or `TestAuth`) without specifying an explicit start month.

### Core Objectives
- Scrapes the last 15 months month-by-month (from newest to oldest) against PowerBI.
- Iterates chronologically (oldest to newest, left-to-right) across the 15-month series.
- Filters out leading left-side nulls (`N`) to identify the first active month containing contracts (`Y`).
- Ignores 1 or 2 isolated null months in the middle of an active series.
- Falls back to the current month (`YYYY-MM`) if all 15 months return no contracts.
- Automatically saves the detected `DefaultStartMonth` to `ScrapeConfig` when `DefaultStartMonth` was previously blank.

---
## Configurações de Retenção e Visualização de Contratos Não Pagos como "Aguardando Pagamento" (`/#/contracts`, `/#/my-contracts`, `/#/profile`)

Possibilidade de configurar, por usuário e persistido no backend, se contratos com status `NORMAL` (ativo) que possuem a coluna `Tem Pagamento = Não` (`HasPayment = false`) devem ser exibidos e computados como `Aguardando Pagamento` tanto na interface quanto nas métricas de retenção e produção.

### Comportamento e Regras
- **Botão "Configurações" e Modal de Configurações**:
  - O antigo botão "Colunas" foi promovido a um botão **"Configurações"** com ícone de engrenagem.
  - O modal agora possui duas seções bem definidas:
    - **Colunas**: visibilidade das colunas da tabela de contratos com opção de restaurar padrão.
    - **Retenção**: botão do tipo switch *"Mostrar contratos como não pago, como 'Aguardando pagamento'"* (por padrão desligado / `off`).
- **Persistência de Preferência por Usuário no Backend**:
  - A preferência do usuário é persistida no banco de dados (`Users.TreatUnpaidActiveAsAwaitingPayment`) e exposta via endpoints `GET /api/users/me/preferences` e `PUT /api/users/me/preferences`.
  - Ao alternar o switch, a preferência é imediatamente atualizada no backend e recarrega os contratos e agregações.
- **Tratamento de Contratos como Aguardando Pagamento**:
  - Quando a opção está ativada:
    - Todo contrato com status `Normal/Active` e `Tem Pagamento = Não` tem seu status mapeado para `Aguardando Pagamento` (badge laranja).
    - Exibe tooltip explicativo customizado: *"Esse contrato tem status NORMAL(ativo) mas ainda não foi confirmado o pagamento"*.
    - É excluído de `Total`, `TotalActive` e do cálculo de retenção (`retention` e `strictRetention`), contando apenas pagamentos comprovados.
  - Quando a opção está desligada (padrão):
    - Comportamento padrão preservado: contratos `Normal/Active` permanecem com status `Ativo` e somam normalmente ao total ativo e retenção.
- **Consistência em Múltiplas Telas**:
  - A regra se reflete na tela de Gerenciamento de Contratos (`ContractsPage`), na visão do vendedor (`MyContractsPage`) e no perfil do usuário (`UserProfile` / `GetUserStats`).

### Arquivos alterados
- **Backend**:
  - `SalesApp.Api/Models/User.cs`: adicionada propriedade `TreatUnpaidActiveAsAwaitingPayment`.
  - `SalesApp.Api/Data/AppDbContext.cs`: configuração da propriedade com valor padrão `false`.
  - `SalesApp.Api/Migrations/20260911160000_AddTreatUnpaidActiveAsAwaitingPaymentToUser.cs` & `.Designer.cs`: migração do Entity Framework Core.
  - `SalesApp.Api/Migrations/AppDbContextModelSnapshot.cs`: snapshot atualizado.
  - `SalesApp.Api/DTOs/UserResponse.cs`: adicionada propriedade `TreatUnpaidActiveAsAwaitingPayment`.
  - `SalesApp.Api/DTOs/UserPreferencesDTOs.cs`: novos DTOs `UserPreferencesResponse` e `UpdateUserPreferencesRequest`.
  - `SalesApp.Api/DTOs/ContractResponse.cs`: adicionada propriedade `IsRemappedToAwaitingPayment`.
  - `SalesApp.Api/Services/IContractAggregationService.cs` & `ContractAggregationService.cs`: suporte a `treatUnpaidAsAwaiting` na agregação.
  - `SalesApp.Api/Repositories/IContractRepository.cs` & `ContractRepository.cs`: suporte a `treatUnpaidAsAwaiting` no agrupamento SQL/memória em `GetAggregationAsync`.
  - `SalesApp.Api/Controllers/UsersController.cs`: endpoints `me/preferences` e atualização de `GetUserStats` e `MapToUserResponse`.
  - `SalesApp.Api/Controllers/ContractsController.cs`: suporte ao parâmetro e preferência de usuário em `GetContracts`, `GetUserContracts` e `MapToContractResponse`.
- **Frontend**:
  - `client/sales-dash/src/services/apiService.ts`: métodos `getUserPreferences` e `updateUserPreferences`.
  - `client/sales-dash/src/services/contractService.ts`: propriedade `isRemappedToAwaitingPayment` em `Contract` e suporte ao parâmetro em `getContracts` e `getUserContracts`.
  - `client/sales-dash/src/shared/ContractStatusBadge.tsx`: suporte a `isRemappedToAwaitingPayment` com tooltip customizado.
  - `client/sales-dash/src/components/ContractsPage.tsx`: botão "Configurações", modal com seções "Colunas" e "Retenção", switch com persistência no backend.
  - `client/sales-dash/src/components/MyContractsPage.tsx`: passagem de `isRemappedToAwaitingPayment` ao badge de status.
- **Testes**:
  - `SalesApp.Tests/Services/ContractAggregationServiceTests.cs`: testes unitários para agregação com `treatUnpaidAsAwaiting` (true/false).
  - `SalesApp.Tests/ContractsControllerTests.cs`: ajuste no matcher de `GetAggregationAsync`.

---

## Filtragem Restritiva de "No Sistema (Ausentes no XLSX)" por Usuários Encontrados na Planilha (`/#/contract-reconciliation`)

Restrição do resultado da aba e do card **"No Sistema (Ausentes no XLSX)"** (`MissingInImport`) para exibir exclusivamente os contratos de usuários que foram identificados em pelo menos uma linha da planilha importada (por matrícula com ou sem zeros à esquerda, e-mail, nome normalizado ou correspondência parcial).

### Comportamento e Regras
- **Usuários Encontrados na Planilha**:
  - Durante o processamento das linhas do arquivo XLSX, o sistema mapeia e registra todos os usuários do sistema que foram identificados (`spreadsheetFoundUserInternalIds`).
  - Um contrato do sistema que não tenha seu número de contrato presente no XLSX só é incluído em `MissingInImport` se estiver atribuído a um usuário presente nesse conjunto (`sc.UserInternalId.HasValue && spreadsheetFoundUserInternalIds.Contains(sc.UserInternalId.Value)`).
- **Exclusão de Contratos Sem Usuário Atribuído**:
  - Contratos no sistema com `UserInternalId == null` são excluídos da lista e do sumário de `MissingInImport`.
- **Exclusão de Usuários Ausentes na Planilha**:
  - Contratos pertencentes a consultores/vendedores que não possuem nenhum contrato ou menção na planilha XLSX não poluem a lista de ausentes.
- **Isolamento de Escopo**:
  - A regra se aplica estritamente a `MissingInImport` e `MissingInImportSummary`. A aba de *Comparação por Usuário* (`UserComparisons`) e as demais divergências preservam seus escopos analíticos integrais.

### Arquivos alterados
- **Backend**:
  - `SalesApp.Api/Controllers/ContractReconciliationController.cs`: coleta de `spreadsheetFoundUserInternalIds` no loop de linhas e filtro condicional no loop de contratos do sistema para `missingInImport`.
- **Testes**:
  - `SalesApp.IntegrationTests/Contracts/ContractReconciliationTests.cs`: teste de integração `Reconcile_ShouldOnlyIncludeMissingInImport_ForUsersFoundInSpreadsheet`.

---

## Otimização de Performance de Relatórios e Prévia Sob Demanda na Edição (`/#/reports`)

Remoção da execução automática de consultas ao abrir a tela de edição de relatórios e otimização profunda no backend para execução de queries analíticas de relatórios em milissegundos (reduzindo o tempo de até 2 minutos em relatórios com períodos longos e filtros de equipe).

### Comportamento e Regras
- **Edição Instantânea (Sem Auto-Query)**:
  - Ao acessar a tela de edição de qualquer relatório (`/#/reports/:id/edit`), a página carrega instantaneamente apenas com os dados e configurações do relatório.
  - A execução de query da prévia inicial foi totalmente removida do ciclo de carregamento (`loadData`).
- **Prévia Exclusivamente Sob Demanda**:
  - A prévia dos dados só é gerada quando o usuário clica explicitamente no botão de prévia na Seção 7 (*"Carregar Prévia"* ou *"Atualizar Prévia"*).
- **Push-down de Filtros de Equipe e Vendedores para o Banco de Dados (SQL)**:
  - Filtro de equipe no modo padrão (*"Membros atuais"*) pré-resolve os identificadores internos (`UserInternalId`) dos membros ativos e filtra diretamente via SQL com o índice composto `IX_Contracts_UserInternalId_SaleStartDate`.
  - Filtro de equipe no modo histórico (*"Histórico do período"*) repassa os `teamIds` para a cláusula point-in-time indexada no banco (`IX_UserTeams_TeamId_Dates_UserInternalId`).
  - Caso a equipe selecionada não possua membros ativos, o sistema realiza um *early return* imediato com contagem zerada sem varrer a tabela de contratos.
- **Desativação de Change Tracking (`AsNoTracking`) e Prevenção de Explosão Cartesiana (`AsSplitQuery`)**:
  - Leitura puramente analítica desvinculada do `ChangeTracker` do Entity Framework Core, poupando CPU e alocação de memória.
  - Junção de coleções filhas (`UserMatriculas`) executada com split queries, eliminando a duplicação cartesiana de linhas no SQLite.
- **Índice Direto em Data de Venda**:
  - Criação e garantia do índice `IX_Contracts_SaleStartDate` na tabela `Contracts` via `AppDbContext` e `DbSeeder` (auto-executável), acelerando buscas por períodos longos (ex: últimos 15 meses).

### Arquivos alterados
- **Frontend**:
  - `client/sales-dash/src/components/Reports/ReportFormPage.tsx`: remoção do disparo automático no `loadData` e ajuste nos botões da Seção 7.
- **Backend**:
  - `SalesApp.Api/Repositories/IContractRepository.cs`: adição de sobrecarga e suporte a `userInternalIds` e `asNoTracking`.
  - `SalesApp.Api/Repositories/ContractRepository.cs`: filtro `userInternalIds` em `BuildFilteredQuery`, `AsNoTracking` e `AsSplitQuery` em `GetAllAsync`.
  - `SalesApp.Api/ReportFilters/Services/ReportFilterService.cs`: push-down de equipe, lojas e emails para o banco, early return e fallback robusto.
  - `SalesApp.Api/Data/AppDbContext.cs`: índice `IX_Contracts_SaleStartDate`.
  - `SalesApp.Api/Data/DbSeeder.cs`: criação idempotente do índice `IX_Contracts_SaleStartDate`.
- **Testes**:
  - `SalesApp.Tests/Services/ReportFilterServiceTests.cs`: testes unitários cobrindo push-down de membros atuais, histórico de equipe e early return para equipe vazia.

---

## Autocomplete MultiSelect no Filtro de Matrícula e Botão "Atualizar" em Meus Contratos (`/#/my-contracts`)

Substituição do campo de texto simples de matrícula na página `/#/my-contracts` por um componente `MultiSelect` com autocomplete, restrito às matrículas ativas do usuário atual, com suporte a persistência no `localStorage` e adição de botão para atualização completa da página.

### Comportamento e Regras
- **MultiSelect com Autocomplete**:
  - Exibe as matrículas ativas do próprio usuário logado (`currentUser.activeMatriculas`).
  - Indica `(Titular)` para a matrícula da qual o usuário é proprietário/titular.
  - Suporta seleção múltipla com chips removíveis, busca interna e limpeza rápida (`clearable`).
  - `id="matriculaFilter"` mantido para acessibilidade e consistência.
- **Suporte no Backend e Exportação**:
  - `GET /api/contracts/user/{userId}` e `ContractRepository.GetByUserIdAsync` atualizados para aceitar `[FromQuery] List<string>? matriculas`, filtrando múltiplos números de matrícula com suporte tanto a `c.Matricula.MatriculaNumber` quanto `c.TempMatricula`.
  - Mantido fallback retrocompatível para o parâmetro singular `matricula`.
  - Exportação Excel (`startMyContractExport`) inclui as matrículas selecionadas.
- **Persistência**:
  - Seleções de matrícula salvas em `localStorage` (`myContracts_matriculas`).
  - O botão "Limpar Filtros" limpa as seleções em tela e remove a chave do `localStorage`.
- **Botão "Atualizar"**:
  - Novo botão posicionado no cabeçalho ao lado das ações principais da página.
  - Recarrega simultaneamente o perfil e matrículas do usuário atual (`refreshCurrentUser`), histórico de equipes (`getMyTeams`), solicitações pendentes e a listagem filtrada de contratos.
  - Notificação de feedback de atualização com estado de loading.

### Arquivos alterados
- **Backend**:
  - `SalesApp.Api/Repositories/IContractRepository.cs`: adição de `List<string>? matriculaNumbers` em `GetByUserIdAsync`.
  - `SalesApp.Api/Repositories/ContractRepository.cs`: filtro para múltiplos números de matrícula.
  - `SalesApp.Api/Controllers/ContractsController.cs`: recepção de `[FromQuery] List<string>? matriculas` no endpoint do usuário.
- **Frontend**:
  - `client/sales-dash/src/services/contractService.ts`: parâmetro `matriculas?: string[]` em `getUserContracts`.
  - `client/sales-dash/src/services/apiService.ts`: parâmetro `matriculas?: string[]` em `startMyContractExport`.
  - `client/sales-dash/src/components/MyContractsPage.tsx`: substituição de input por `MultiSelect`, useMemo de opções ativas, persistência no `localStorage` e botão "Atualizar".
- **E2E Tests**:
  - `client/e2e-test/e2e/contracts_ui_enhancements.spec.ts`: adaptação do teste de empty state.
  - `client/e2e-test/e2e/my_contracts_matricula_autocomplete.spec.ts`: suíte E2E cobrindo renderização das opções, filtragem simples e múltipla, botão Atualizar e Limpar Filtros.
  - `client/e2e-test/playwright.config.ts`: registro em `tear-3a-hierarchy`.

---

## Comparação por Usuário na Reconciliação de Contratos (`/#/contract-reconciliation`)

Adicionada nova análise e aba **"Comparação por Usuário"** na ferramenta de Reconciliação de Contratos (`/#/contract-reconciliation`), permitindo cruzar a produção e quantidade de contratos entre a planilha de auditoria (XLSX) e o banco de dados do sistema, por vendedor/usuário.

### Comportamento e Regras
- **Filtros Respeitados**: Todos os filtros de cabeçalho da reconciliação (Data Inicial, Data Final, Equipe e Usuário Específico) são rigorosamente respeitados:
  - Se uma equipe for selecionada, apenas os membros e contratos pertencentes àquela equipe e período são computados, exibindo inclusive membros com 0 contratos em ambos os lados.
  - Se um usuário específico for selecionado, os dados refletem apenas a produção desse usuário.
  - O intervalo de datas de venda delimita os contratos do sistema e as linhas da planilha.
- **Reconhecimento de Colunas (Aliases)**: Suporte a colunas como `"Consultor"`, `"Consultora"`, `"Vendedor"`, `"Vendedora"`, `"Usuário"`, `"Nome"`, além de e-mail e matrícula.
- **Normalização de Nomes**:
  - Sanitização com remoção de acentos/diacríticos (`FormD`), colapso de múltiplos espaços em branco e conversão para minúsculas (`ToLowerInvariant`), garantindo o cruzamento de nomes mesmo com pequenas divergências tipográficas entre planilha e sistema.
  - Chaveamento consistente no agrupamento usando a identidade canônica do sistema para somar no mesmo registro a planilha e o sistema.
- **Toggle de Correspondência Parcial Única**:
  - Opção no formulário de filtros: *"Permitir correspondência parcial de nomes de consultor/vendedor (se único)"*.
  - Quando habilitado, caso não haja match exato, busca candidatos que contenham o nome. Se encontrar **exatamente 1 consultor**, vincula; se houver ambiguidade (mais de 1) ou nenhum, mantém não atribuído.
- **Tabela de 4 Colunas**:
  1. **Nome do Usuário**: Identificação do vendedor ou indicação de "Não atribuído / Sem Usuário".
  2. **Total Planilha**: Soma financeira (`totalAmount`) dos contratos do vendedor encontrados na planilha XLSX.
  3. **Total Sistema**: Soma financeira (`totalAmount`) dos contratos do vendedor cadastrados no sistema dentro do período.
  4. **Qtd Contratos**: Indicador da diferença de quantidade de contratos entre a planilha e o sistema (`XLSX - Sistema`), com badge dinâmica e detalhamento:
     - `+N`: Badge verde quando o XLSX possui contratos a mais do que o sistema (`+N (X xlsx / Y sistema)`).
     - `-N`: Badge vermelha quando o XLSX possui contratos a menos do que o sistema (`-N (X xlsx / Y sistema)`).
     - `0`: Badge neutra quando a quantidade é idêntica (`0 (X contratos)`).
- **KPI Card Dedicado**: Novo card azul no painel de resumo de reconciliação exibindo o número total de usuários analisados e quantos possuem divergência de contratos.
- **Busca em Tempo Real**: Barra de pesquisa integrada para filtrar rapidamente os usuários da tabela.
- **Exportação CSV**: Botão "Exportar Relatório CSV" exporta a relação completa com as 4 colunas formatadas para download (`reconciliacao_comparacao_usuarios_YYYY-MM-DD.csv`).

### Arquivos alterados
- **Backend**:
  - `SalesApp.Api/DTOs/ContractReconciliationDTOs.cs`: criação do DTO `UserComparisonItemDto` e adição da propriedade `UserComparisons` no `ContractReconciliationResultDto`.
  - `SalesApp.Api/Controllers/ContractReconciliationController.cs`: normalização de nomes, inclusão de aliases `consultor`/`vendedor`, toggle `allowPartialNameMatch`, consolidação de totais financeiros e contagens de contratos por usuário tanto do XLSX quanto do sistema respeitando escopo de equipe e usuário.
- **Frontend**:
  - `client/sales-dash/src/services/apiService.ts`: adição da interface `UserComparisonItem`, campo `userComparisons` e parâmetro `allowPartialNameMatch` em `reconcileContracts`.
  - `client/sales-dash/src/components/ContractReconciliationPage.tsx`: nova aba, card de KPI, tabela comparativa com badges de saldo, toggle de correspondência parcial e exportação CSV.
  - `client/sales-dash/src/components/ContractReconciliationPage.css`: estilização do card de KPI azul.

---

## Filtro de Equipe em Meus Contratos (`/#/my-contracts`)

Adicionado filtro MultiSelect de **Equipe** na página `/#/my-contracts`, permitindo que o usuário filtre seus contratos pela equipe à qual pertencia na época da venda.

### Comportamento
- O filtro exibe apenas as equipes às quais o usuário logado pertence ou pertenceu (históricas e atuais).
- A filtragem considera a data de participação: um contrato é incluído se `UserTeam.StartDate ≤ SaleStartDate ≤ UserTeam.EndDate` (ou `EndDate` nulo = ainda ativo).
- Suporta múltipla seleção (MultiSelect com busca e clear).
- Exibe "Todos" por padrão — sem persistência em `localStorage`.
- O filtro é incluído na exportação Excel (`startMyContractExport`).
- O botão "Limpar Filtros" também reseta a seleção de equipes.

### Arquivos alterados
- **Backend**: `IContractRepository.cs`, `ContractRepository.cs`, `ContractsController.cs`, `UsersController.cs` (novo `GET /users/me/teams`)
- **Frontend**: `apiService.ts` (`getMyTeams`, `startMyContractExport`), `contractService.ts` (`getUserContracts`), `MyContractsPage.tsx`
- **E2E**: `my_contracts_team_filter.spec.ts` (tear-3a-hierarchy)

### Cobertura E2E (`my_contracts_team_filter.spec.ts`)
- `GET /users/me/teams` retorna apenas as equipes do vendedor (históricas + atuais)
- MultiSelect renderiza com opções corretas na UI
- Selecionar uma equipe dispara `teamIds` no request para `/contracts/user/{id}`
- Filtro temporal: contrato do período Alpha visível com Alpha selecionado, Beta ausente
- Filtro temporal inverso: contrato do período Beta visível com Beta selecionado, Alpha ausente
- "Limpar Filtros" reseta o MultiSelect e esconde o botão

---

## Desativação Direta de Usuário e Ferramenta Admin de Migração de Contratos (Direct User Deactivation & Admin Contract Migration Tool)

Esta funcionalidade atualiza o ciclo de vida e desativação de usuários no sistema e introduz uma ferramenta administrativa dedicada para migração manual de contratos entre usuários.

### Core Objectives
- **Desativação Direta sem Migração Compulsória**:
  - Usuários podem ser desativados diretamente através da listagem (`DeleteUserModal`) ou na tela de edição (`UserForm`) sem a obrigatoriedade de migrar seus contratos ativos previamente para um gestor/superior.
  - Ao desativar o usuário, `IsActive` é alterado para `false`, impedindo o login no sistema e encerrando vínculos ativos de equipe e classificações.
  - Os contratos do usuário inativo **permanecem intactos** em seu nome e continuam sendo listados nas consultas, relatórios e telas de contratos normalmente, com o nome do vendedor original.
  - O modal de exclusão/desativação (`DeleteUserModal`) foi simplificado para uma confirmação direta e amigável, eliminando o antigo assistente de mapeamento por contrato e superior obrigatório.
- **Ferramenta Admin de Migração de Contratos (`/#/admin-tools/migrate-contracts`)**:
  - Nova funcionalidade adicionada à seção **Ferramentas Admin** no menu lateral, com acesso restrito a Superadministradores.
  - Permite a transferência de contratos de um consultor de origem (`From`) para um consultor de destino (`To`) informando os e-mails com suporte a busca/autocomplete por nome ou e-mail.
  - Inclui opção (toggle) para migrar também as matrículas ativas do consultor de origem para o de destino (`MigrateMatricula`), garantindo a preservação e unificação de titularidade de matrículas quando desejado.
  - Preserva os endpoints existentes de migração de contratos (`/api/contracts/user/{userId}/migrate-preview` e `/api/contracts/user/{userId}/migrate`) intactos para garantir retrocompatibilidade.

---

## Reestruturação da Navegação Lateral (Sidebar Menu Restructuring)

Reorganização da navegação principal do sistema (`Menu.tsx`) para agrupar funcionalidades correlatas em categorias expansíveis e melhorar a ergonomia de acesso a contratos e dados.

### Core Objectives
- **Posicionamento de "Meus Contratos" logo após "Contratos"**:
  - O link de navegação para `#/my-contracts` foi reposicionado imediatamente abaixo de `#/contracts` (visível para todos os usuários elegíveis), facilitando a alternância entre contratos globais e contratos pessoais.
- **Grupo Expansível "Dados & Relatórios"**:
  - Novo item pai colapsável com ícone de banco de dados (`IconDatabase`), aberto por padrão quando em qualquer subrota de relatórios/dashboards.
  - Agrupa os itens de navegação:
    - **Relatórios** (`#/reports`)
    - **Dashboards** (`#/views`)
- **Grupo Expansível "Importação"**:
  - Item pai colapsável com ícone de importação de arquivos (`IconFileImport`), exibido para usuários com permissão de execução, histórico ou superadmin (`imports:execute`, `imports:history` ou `superadmin`).
  - Agrupa os itens de navegação:
    - **Assistente de Importação** (`#/import-wizard`)
    - **Histórico de Importação** (`#/import-history`)
    - **Extração Power Bi** (`#/scrapes`, exclusivo para usuários do perfil `superadmin`)
- **Estado Reativo e Suporte a Responsividade**:
  - Abertura automática inteligente dos grupos ao navegar diretamente ou via hash change para qualquer subrota filha.
  - Fechamento automático da barra de navegação ao clicar em qualquer item no modo mobile.

---

## Calendário de Equipes por Usuário (Team Calendar Timeline)

Esta funcionalidade adiciona uma visão interativa de linha do tempo e calendário de equipes (`#/teams/calendar`), permitindo visualizar e ajustar de forma visual os períodos de vínculo de equipes de cada usuário descendente (Níveis 1, 2 e 3) do administrador logado, com preview dos contratos afetados pela transição.

### Core Objectives
- **Submenu Expansível "Equipes" (`Menu.tsx`)**:
  - Transforma o item de navegação "Equipes" em um menu expansível com as opções:
    - **Lista** (`#/teams`): listagem e gerenciamento padrão de equipes.
    - **Calendário** (`#/teams/calendar`): visualização de linha do tempo por usuário.
- **Visualização Hierárquica por Níveis (Nível 1, 2 e 3)**:
  - Painel lateral com lista de usuários ordenada por níveis de descendência (Nível 1, depois Nível 2 e Nível 3).
  - Filtros rápidos por nível e busca em tempo real por nome, e-mail ou equipe.
  - Indicadores visuais de equipe atual (ou "Sem equipe") e contagem de períodos.
- **Linha do Tempo Interativa de Equipes (`Timeline Track`)**:
  - Renderiza todos os períodos de histórico de equipes do usuário ao longo do tempo como blocos coloridos e proporcionais.
  - Exibe nome da equipe, datas formatadas e duração calculada.
  - Handles arrastáveis nas bordas de transição entre equipes adjacentes para ajuste visual das datas de corte.
- **Regra de Intervalo Mínimo de 1 Semana**:
  - Restrição rígida de que nenhum período de equipe pode ter duração inferior a 7 dias (1 semana), validada tanto visualmente no drag quanto no backend.
- **Modal de Confirmação com Preview de Contratos**:
  - Ao soltar o ajuste de data ou clicar no botão de ajuste, um modal exibe:
    - Nova data de corte de transição entre a equipe anterior e a nova equipe.
    - Tabela comparativa dos **5 contratos mais recentes** da equipe anterior (antes da data).
    - Tabela comparativa dos **5 contratos mais antigos** da nova equipe (a partir da data).
    - Campos detalhados: ID do Contrato, Data da Venda, Nome do Cliente (`CustomerName`) e Matrícula.
- **Card de Destaque "Equipe Atual" e Ações Rápidas**:
  - Exibe a equipe ativa com badge colorido, data de início, tempo de permanência formatado e botão de ação primário `[+ Atribuir Nova Equipe]` (ou `[+ Atribuir Primeira Equipe]`).
- **Wizard de Atribuição de Nova Equipe (`AssignTeamWizardModal`)**:
  - Fluxo assistido em 4 passos:
    - **Passo 1 (Seleção da Equipe)**: Dropdown de equipes permitidas na hierarquia (gestor logado + subordinados até 3 níveis) com exibição de Loja, Gestor e membros ativos, acompanhado da opção habilitada por padrão *"Mudar também o superior direto (usuário pai) para {Gestor da Equipe}"*.
    - **Passo 2 (Data de Início)**: Definição da data de início na nova equipe e encerramento da equipe anterior, com aviso informativo se a permanência na equipe anterior for inferior a 14 dias (*"Não é normal pertencer a uma equipe por tão poucos dias..."*).
    - **Passo 3 (Preview de Contratos)**: Consulta dinâmica e tabela comparativa dos contratos antes/depois da data de corte.
    - **Passo 4 (Confirmação)**: Resumo visual da transição, nova equipe e novo superior direto com botão de confirmação.
- **Filtro Temporal de Contratos por Equipe (Point-in-Time Matching)**:
  - Ao filtrar contratos por equipe na listagem de Contratos (`ContractsPage`), o sistema consulta a vigência temporal (`UserTeams.StartDate` até `UserTeams.EndDate`) do vendedor em relação à data da venda (`Contract.SaleStartDate`).
  - Garante que contratos faturados quando o membro pertencia a uma equipe continuem pertencendo àquela equipe no histórico, mesmo após o membro ser transferido para outra equipe.
  - Implementado via subquery correlacionada `EXISTS` em SQL/EF Core com índices compostos `(UserInternalId, SaleStartDate)` em `Contracts` e `(TeamId, StartDate, EndDate, UserInternalId)` em `UserTeams`.
- **Endpoints de Backend Dedicados**:
  - `GET api/teams/calendar`: consulta a hierarquia de usuários (níveis 1, 2 e 3) e carrega o histórico de equipes ordenado.
  - `GET api/teams/calendar/available-teams`: lista de equipes sob a gestão do admin logado ou subordinados até 3 níveis com seus respectivos gestores.
  - `POST api/teams/calendar/assign-team`: encerra o vínculo ativo anterior, cria o novo vínculo de equipe atomicamente e atualiza o `ParentUserId` para o gestor da nova equipe com validação contra ciclos hierárquicos.
  - `GET api/teams/calendar/contract-preview`: consulta os contratos antes/depois da data de corte para o usuário.
  - `PUT api/teams/calendar/adjust-boundary`: atualiza atomicamente as datas de transição de equipes com validação do período mínimo.
  - `DELETE api/teams/{id}/members/{userId}/period/{userTeamId}`: exclui um período de equipe do histórico do usuário aplicando regras de autocura/continuidade contígua entre os períodos vizinhos.
- **Ordenação Decrescente do Histórico Vertical ("Mais Novo para o Mais Velho")**:
  - A lista de cards de períodos é exibida em ordem cronológica decrescente (o período ativo/mais recente sempre no topo e os períodos passados para baixo), garantindo leitura clara e focada no estado mais recente.
  - A linha do tempo gráfica horizontal mantém a progressão da esquerda (passado) para a direita (presente), preservando a coerência visual temporal.
- **Exclusão de Períodos do Histórico com Continuidade Automática**:
  - Cada card de período no histórico conta com botão de exclusão que aciona modal de confirmação.
  - Regras de integridade ao excluir:
    - *Entre dois períodos*: o período anterior é automaticamente estendido para encostar no posterior (`anterior.EndDate = posterior.StartDate - 1 dia`), eliminando lacunas (zero gaps).
    - *Período ativo*: o período imediatamente anterior torna-se o novo período ativo (`EndDate = null`).
    - *Período mais antigo*: o posterior é preservado sem alterações.
    - *Único período*: removido sem afetar outros vínculos, deixando o usuário sem equipe ativa.

---

## Detalhamento de Erros e Validação no Cadastro e Edição de Contratos (Contract Form Error Handling & Validation)

Esta funcionalidade aprimora a experiência do usuário ao criar ou editar contratos diretamente pelo formulário de contratos (`ContractForm`), eliminando mensagens de erro genéricas, traduzindo e detalhando todas as falhas de validação de modelo e regras de negócio em português claro, destacando o alerta visualmente no topo do formulário com rolagem automática, e fornecendo uma instrução direta e explícita sobre a remoção de números no campo de nome do cliente.

### Core Objectives
- **Validação Específica do Nome do Cliente**:
  - Tanto no backend (`ValidUserNameAttribute`) quanto no frontend (`ContractForm`), caso o campo de nome do cliente contenha números/dígitos, a submissão é bloqueada com mensagem clara e direta:
    *"O campo Nome do Cliente não pode conter números. É necessário remover os números do campo cliente para poder salvar."*
- **Detalhamento das Mensagens de Erro em Português**:
  - DTOs de contrato (`ContractRequest` e `UpdateContractRequest`) atualizados com anotações `[Display(Name = ...)]` e mensagens de validação traduzidas para português.
  - Endpoints de criação e edição (`ContractsController.cs`) traduzidos com detalhamento sobre matrícula (não pertencente ao vendedor, inativa ou inexistente), vendedor sem matrícula ativa vinculada, duplicidade de número de contrato, status inválido e restrições de hierarquia.
  - O serviço frontend (`contractService.ts`) processa estruturas de resposta padrão do ASP.NET Core `ProblemDetails` e dicionários de erro (`errors: { Field: [...] }`), extraindo todas as mensagens e combinando-as em texto legível em vez de retornar mensagens em inglês ou genéricas como *"Falha ao salvar contrato"*.
- **Experiência Visual e Rolagem Automática**:
  - O modal exibe um componente Mantine `<Alert>` em destaque vermelho no topo do formulário contendo a lista formatada de pendências.
  - Ao ocorrer qualquer erro de validação ou resposta da API, o formulário realiza uma rolagem suave (`scrollIntoView({ behavior: 'smooth', block: 'start' })`) levando o usuário imediatamente até o alerta no topo para fácil visualização e correção.

---

## Visibilidade de Contratos por Matrículas Vinculadas ao Administrador (Admin Linked Matriculas)

Esta funcionalidade expande o escopo de visualização de contratos na listagem de contratos (`Contracts list`), permitindo que administradores (`Admin`) visualizem contratos diretamente vinculados às matrículas às quais estão associados (seja como proprietário/owner ou como membro), mantendo a integridade da hierarquia de usuários.

### Core Objectives
- **Escopo Baseado em Matrículas Vinculadas (`AdminLinkedMatriculas`)**:
  - Identifica no `UserScopeService` todas as matrículas ativas e não expiradas diretamente vinculadas ao usuário administrador logado (`UserMatriculas`).
  - Disponibiliza a propriedade `AdminLinkedMatriculas` no contexto de escopo (`UserScopeContext`).
- **Inclusão Aditiva de Contratos no Repositório (`ContractRepository`)**:
  - Contratos vinculados a uma matrícula do administrador (`AdminLinkedMatriculas`) passam a ser visíveis se:
    1. O contrato **não possui usuário atribuído** (`UserInternalId == null`), OU
    2. O contrato está atribuído a um usuário que pertence à **árvore de subordinados** do administrador (`AllowedUserIds`).
  - Contratos atribuídos a usuários de ramos hierárquicos não subordinados permanecem devidamente restritos e inacessíveis.
- **Preservação do Escopo Hierárquico Existente**:
  - Toda a lógica de visibilidade hierárquica baseada em `AllowedUserIds` (BFS descendente a partir de `ParentUserId`) e `AllowedMatriculas` é preservada sem alterações regressivas.

---

## Ordenação Prioritária de Contratos Órfãos por Matrícula do Administrador (Orphan Contracts Priority Ordering)

Esta funcionalidade define uma ordenação prioritária na listagem e paginação de contratos para contratos órfãos (sem vendedor atribuído, `UserInternalId == null`), priorizando a proximidade com o administrador logado:

### Core Objectives
- **Classificação por Grupos de Prioridade**:
  - **Grupo 0 (Prioridade Máxima)**: Contratos órfãos cuja matrícula pertence diretamente ao administrador logado como titular/proprietário (`UserMatricula.IsOwner == true`, conjunto `AdminOwnedMatriculas`).
  - **Grupo 1 (Prioridade Secundária)**: Contratos órfãos cuja matrícula está vinculada ao administrador como membro secundário (`UserMatricula.IsOwner == false`, conjunto `AdminLinkedMatriculas`).
  - **Grupo 2 (Demais Órfãos)**: Contratos órfãos vinculados a outras matrículas permitidas no escopo (ex.: de sua árvore de subordinados).
  - **Grupo 3**: Contratos que já possuem vendedor atribuído (`UserInternalId != null`).
- **Critério de Desempate Temporal**:
  - Dentro de cada grupo de prioridade, os contratos são ordenados por **Data da Venda decrescente (`SaleStartDate DESC`)**.
- **Comportamento para SuperAdmin**:
  - Para usuários SuperAdmin (escopo global), a ordenação padrão por `SaleStartDate DESC` é mantida integralmente sem priorização arbitrária.

---

## Reconciliação de Contratos por Equipe e Novas Divergências de Auditoria (Team Reconciliation & Audit Mismatches)

### Core Objectives
- **Filtro de Equipe (`Team`)**:
  - Novo campo de seleção de equipes no formulário de reconciliação.
  - Ao selecionar uma equipe, o dropdown de seleção de usuários passa a listar automaticamente apenas os membros **ativos** pertencentes àquela equipe (`isActive = true`).
  - Ao alterar ou limpar a equipe selecionada, a seleção de usuário é redefinida com segurança.
  - No backend, ao submeter com uma equipe selecionada (sem usuário individual), os contratos do sistema e o cruzamento com o XLSX são filtrados estritamente pelos membros ativos daquela equipe.
- **Rótulo Dinâmico para Contratos Ausentes na Planilha**:
  - Quando uma equipe está selecionada, o card de KPI e a aba correspondente passam a indicar expressamente os contratos da equipe: *"Contratos da Equipe [Nome da Equipe] ausentes no XLSX"*.
- **Divergência de Data (`Date Mismatches`)**:
  - Identifica contratos presentes tanto na planilha XLSX quanto no sistema cuja data de venda (`SaleStartDate` vs data extraída da planilha) seja divergente (considerando apenas a parte da data).
  - Exibe card de KPI dedicado com contagem e valor total, além de aba interativa detalhando número do contrato, data no sistema, data no XLSX, valor e usuário.
- **Divergência de Vendedor (`Seller Mismatches`)**:
  - Identifica contratos presentes em ambas as fontes, porém atribuídos a vendedores/usuários diferentes entre o sistema e a planilha importada.
  - Exibe card de KPI dedicado com contagem e valor total, além de aba interativa exibindo o vendedor no sistema, vendedor identificado no XLSX, valor e data de venda.
- **Divergência de Status (`Status Mismatches`)**:
  - Identifica contratos presentes em ambas as fontes cujo status difere entre o sistema (`Contract.ContractStatusId` / `ContractStatus.Name`) e a planilha XLSX (com suporte a aliases e mapeamento canônico).
  - Exibe card de KPI dedicado com contagem e valor total, além de aba interativa exibindo o status no sistema, status no XLSX, vendedor, valor e data de venda.
- **Exportação CSV Completa**:
  - Todas as abas de divergência contam com suporte à exportação de relatórios em formato CSV compatível com Excel.

---

## Criação de Usuário por Administrador: Gestor, Matrícula e Equipe Padrão

Esta funcionalidade simplifica e automatiza o processo de criação de novos usuários por administradores (`Admin`), preenchendo automaticamente o gestor com o administrador logado, selecionando por padrão a matrícula própria do gestor e vinculando o novo usuário à equipe do gestor.

### Core Objectives
- **Preenchimento Automático do Gestor**: Ao abrir o modal de criação de usuário como Administrador, o campo `"Usuário Pai"` é preenchido automaticamente com o e-mail do administrador autenticado, mantendo a possibilidade de alteração para outros usuários subordinados na sua hierarquia. Para Superadministradores, o campo inicia vazio.
- **Usar Matrícula do Gestor**:
  - Opção `"Usar matrícula do gestor"` marcada por padrão (`checked`).
  - Caso o gestor possua exatamente 1 matrícula como proprietário (`isOwner = true`), esta matrícula é selecionada e exibida automaticamente.
  - Caso o gestor seja proprietário de 2 ou mais matrículas, um menu de seleção (`Select`) é exibido contendo apenas as matrículas onde o gestor é o proprietário.
  - Caso o gestor não possua matrículas próprias, uma mensagem informativa é exibida e o campo manual de matrícula fica disponível.
  - Caso a opção seja desmarcada, o campo de entrada manual de matrícula é habilitado.
  - Usuários criados através desse fluxo são vinculados à matrícula como membros (`isOwner = false`).
- **Participação na Equipe do Gestor**:
  - Caso o gestor pertença a uma equipe ativa (`currentTeamName`), a opção `"Participar da equipe [Nome da Equipe]"` é exibida e marcada por padrão (`checked`).
  - Caso o gestor não possua equipe vinculada, o campo de equipe permanece oculto.
  - Ao salvar o cadastro, o novo usuário é inserido automaticamente como membro ativo da equipe informada (`UserTeam`).
- **Atualização Reativa**: Ao trocar o gestor selecionado no formulário, as matrículas próprias e a equipe são consultadas e atualizadas dinamicamente.

---

## Coluna "Usuário Ativo" nos Relatórios (Reports)

Esta funcionalidade adiciona a coluna de saída **"Usuário Ativo"** na seleção de campos e projeção de resultados dos relatórios (`Reports` / `ReportFilters`). O campo avalia se o vendedor/usuário responsável é considerado ativo de acordo com critérios temporais de acesso e criação de conta combinados com o status cadastral ativo.

### Core Objectives
- Disponibilizar a coluna **"Usuário Ativo"** sob a fonte de dados `Users_Contract` (e `Users_Matricula`) no modal de seleção de colunas do relatório.
- Projetar o valor booleano formatado em texto (`"Sim"` / `"Não"` / `"—"`) em tabelas de visualização, visualizações compartilhadas (`Views`) e exportações.

### Critérios de Avaliação do Usuário Ativo
O status ativo (`"Sim"`) é determinado quando todas as condições a seguir são atendidas simultaneamente (**AND**):
1. **Cadastro Ativo**: `User.IsActive == true`.
2. **Criação da Conta**: Conta criada há pelo menos 15 dias (`User.CreatedAt <= now - 15 dias`).
3. **Último Acesso**: Usuário acessou o sistema nos últimos 30 dias (`User.LastAccessedAt != null` e `User.LastAccessedAt >= now - 30 dias`).
4. **Sem Usuário Atribuído**: Caso o contrato não tenha vendedor/usuário associado (`User == null`), o valor retornado é `"—"`.
5. **Critérios Não Atendidos**: Caso o usuário exista mas qualquer um dos critérios acima não seja satisfeito (ex: sem login registrado, login há mais de 30 dias, conta com menos de 15 dias de criação ou desativada), retorna `"Não"`.

### Key Capabilities
- **Disponibilidade em Colunas**: Exposto em `GetAvailableColumns` na API e selecionável na interface de criação/edição de relatórios (`ReportFormPage.tsx`).
- **Resolução Determinística**: Função pura `ResolveUserActive(User? user, DateTime? referenceTime = null)` em `ReportFilterService` para projeção ágil durante a execução do relatório.

---

## High-Volume File Import Performance & Timeout Optimization (1.7MB+ / 15k+ Rows)

This feature optimizes the bulk import pipeline to reliably process large files (such as 1.7MB+ `contractDashboard` exports containing 15,000+ rows) without hitting proxy timeouts, memory bloat, or EF Core change tracking degradation.

### Core Objectives
- Prevent `"Failed to confirm import"` and `504 Gateway Timeout` errors when confirming high-volume dashboard and contract imports.
- Eliminate EF Core `ChangeTracker` graph accumulation across batch iterations by using `AsNoTracking()` on bulk lookups and explicitly clearing the tracker between 500-row chunks.
- Explicitly persist modified and restored entities via `_context.Contracts.UpdateRange()` and `_context.PendingContractClaims.Update()`.
- Replace global full-table pending claims scanning with targeted SQL-filtered queries matching the current batch's contract numbers.
- Increase Nginx reverse-proxy read/send timeouts to 300 seconds for `/api` endpoints across production, local, and E2E configurations.
- Provide interactive button loading spinner and informational progress banner during import confirmation so users know large files are actively processing.
- Provide descriptive, user-friendly frontend timeout notifications on gateway timeout responses (504/502).

---

## Atualizar Data do Contrato (`SaleStartDate`) no Import Upload (contractDashboard)

This feature introduces an **"Atualizar data do contrato"** option when importing sales via `contractDashboard` upload. Turned off by default (`false`), when enabled it allows existing contracts in the system to have their `SaleStartDate` updated to the value specified in the uploaded file.

### Core Objectives
- Provide an option `"Atualizar data do contrato"` (checkbox, default `false`) on the `contractDashboard` import modal.
- Allow updating `SaleStartDate` on existing contracts when turned on and a valid date is present in the row.
- Keep existing contract start dates untouched when the toggle is turned off (default behavior).
- Thread the option through DTOs (`ColumnMappingRequest`, `ConfirmImportRequest`), controller endpoints, service layer (`IImportExecutionService`, `ImportExecutionService`), and frontend UI (`BulkImportModal.tsx`, `apiService.ts`).

---

## Idempotent User Re-Import (`users.xlsx`) in Import Wizard

This feature ensures that re-importing `users.xlsx` via Step 2 of the Import Wizard (`/api/wizard/step2-import`) is fully idempotent and succeeds cleanly when executed multiple times.

### Core Objectives
- Prevent `UNIQUE constraint failed: Users.Email` database errors when re-importing existing users in `users.xlsx`.
- Safely update `ImportSession` records without re-marking attached EF Core navigation entity graphs (such as `UploadedBy`) as `Added`.
- Enable `UserRepository.GetByEmailAsync` to look up existing user records regardless of their `IsActive` state, preventing duplicate insert attempts.
- Automatically reactivate (`IsActive = true`) and update details when an inactive user is re-imported.

---

## Scrape Diagnostics & Auth Step Logging (PowerBI Extrações)

This feature provides step-by-step diagnostic logging and immediate authentication failure detection for PowerBI extractions, capturing detailed status reports and remaining attempt warnings.

### Core Objectives
- Detect authentication errors (`"Usuário ou senha inválida"`) and 403 Forbidden attempts warnings (`"Você ainda possui mais X tentativas..."`) immediately upon login form submission.
- Prevent waiting for full navigation timeouts when credentials are wrong.
- Record step-by-step diagnostic logs (`AuthSteps`), authentication status (`AuthStatus`), error messages (`AuthMessage`), and PowerBI report loading indicators (`PowerBiLoaded`) in DynamoDB per scrape job.
- Display diagnostic badges, PowerBI report indicators, and interactive step log modals in both the **Histórico de Extrações** detail view (`/#/scrapes/runs/:runId`) and the **Testar Autenticação** modal.

---

## User Last Access Tracking (`LastAccessedAt`)

This feature tracks when users last accessed the system (`LastAccessedAt`), throttled to once per 24 hours per user to prevent unnecessary database writes on every API request. The last access timestamp is exposed in API endpoints and displayed in the Users table.

### Core Objectives
- Track the exact date and time when a user accesses the application or API.
- Eliminate database write overhead on standard API requests by implementing a 24-hour in-memory sliding cache throttle (`ConcurrentDictionary<Guid, DateTime>`).
- Update `LastAccessedAt` immediately upon explicit login (`/api/auth/token`).
- Display user last access timestamps on the Users table (`/#/users`), with `"Never"` as the fallback for users who have not yet accessed the system.

### Key Capabilities
- **24-Hour Database Throttle**: Middleware checks in-memory timestamp cache on authenticated requests. If the user's last DB update was < 24 hours ago, DB writes are skipped entirely.
- **Background Asynchronous Updates via Root Scope Factory**: When the 24-hour threshold is exceeded, the update runs asynchronously in a non-blocking background task using the root-level `IServiceScopeFactory` to safely create a new `IServiceScope`, completely decoupled from the short-lived HTTP request lifecycle to eliminate `ObjectDisposedException`.
- **Login Instant Update**: Explicit user login via `/api/auth/token` updates `LastAccessedAt` instantly and updates the in-memory cache.
- **Users Table Display**: Adds an **"Último Acesso"** column to the Users page table, displaying formatted dates (`DD/MM/YYYY`) or `"Never"` if null.

## Reconciliação de Contratos (Ferramentas Admin)

This feature introduces a contract reconciliation audit tool under **"Ferramentas Admin"** (`/#/contract-reconciliation`), allowing administrators to upload an XLSX file of expected customer contracts and cross-reference them against system contracts for a selected date range and user.

### Core Objectives
- Resolve contract count and total amount discrepancies reported by users/customers.
- Allow admins to select a `startDate`, `endDate`, and optional target `userId`.
- Parse uploaded `.xlsx` or `.csv` files on-the-fly in memory without writing temp records to the database.
- Categorize contract mismatches into 4 distinct breakdown metrics with detailed expandable tables and CSV export.

### Key Capabilities
- **Cross-Reference Breakdown Categories**:
  1. **Ausentes no Sistema**: Contracts present in XLSX (for user) that do not exist in the database within the date range.
  2. **Ausentes no XLSX**: System contracts for user within the date range that are missing in the XLSX file.
  3. **Divergência de Valor**: Contracts present in both sources for user where `|SystemAmount - XlsxAmount| > 0.01`.
  4. **Sem Usuário Atribuído**: Contracts in XLSX where user identifier (email, matricula, CPF, or user ID) is missing or cannot be matched to any system user.
- **KPI Summary Cards**: 4 visual status cards with totals and amounts.
- **Interactive Data Table**: Search bar filter by contract number or user name + instant CSV export for each category.
- **Role-Based Access**: Restricted to superadmin access under **"Ferramentas Admin" -> "Reconciliação de Contratos"**.

## Teams Page State & Store Filters (Superadmin Only)

This feature adds **Estado** (State) and **Loja** (Store) `MultiSelect` filters on the `/#/teams` page, exclusively visible to **superadmins**.

### Core Objectives
- Allow superadmins to filter the Teams list by state and/or store.
- Apply **AND** logical combination when both State and Store filters are selected.
- Hide teams that have no store assigned whenever any State or Store filter is active.
- Restrict filter controls so they are visible strictly to superadmins (`currentUserRole === 'superadmin'`).

### Key Capabilities
- **State Filter**: Multi-select dropdown listing states associated with active stores.
- **Store Filter**: Multi-select dropdown listing all active stores.
- **AND Filter Combination**: Teams must match all active filter criteria.
- **Role-Based Visibility**: Only rendered for superadmins; standard admins and regular users see the normal search input.
- **Session Memory**: In-memory filter state (not persisted across page navigation).

## Team Creation & Admin Promotion via Requests (Solicitações)

This feature enables users to request team creation directly through the unified **Solicitações** system. Upon approval by a superadmin or parent admin (superior in hierarchy), the system automatically creates the new team, sets the requester as its owner (admin), and promotes the requester's role to `admin`.

### Core Objectives
- Allow users of any role to submit a team creation request using the prompt: `"Eu sou Guimel agora, quero criar minha equipe"`.
- Enforce team name uniqueness validation in Portuguese (`"Nome da equipe já existe"`) both at request submission and at approval execution.
- Provide an optional choice for the user to change their email to an institutional email (`@autorizadoademicon.com.br`) when becoming Guimel (`"Quero mudar meu email para o institucional"`).
- Validate the institutional email domain (`@autorizadoademicon.com.br`) and ensure email uniqueness both at submission and on approval.
- Enable superadmins and superior admins (parentAdmin in hierarchy) to approve or reject the request.
- Automatically execute team creation, owner assignment, team membership creation, user role promotion to `Admin` (roleId = 2), and institutional email update upon approval.

### Key Capabilities
- **Request Type**: `CreateTeam` in `ApprovalRequestType`.
- **UI Option**: Select dropdown option labelled `"Eu sou Guimel agora, quero criar minha equipe"` visible across user roles.
- **Institutional Email Option**: Checkbox `"Quero mudar meu email para o institucional"` revealing a mandatory email input (validated to match `*@autorizadoademicon.com.br`).
- **Immediate Validation**: Checks for existing team names and email uniqueness/domain in Portuguese during submission to prevent duplicate requests.
- **One-Step Execution**: On approval by superadmin or parent admin, creates `Team`, links `UserTeam`, updates user's `RoleId` to `Admin`, and updates user's `Email` to the institutional email if requested.
- **Request Display**: Table and details display the requested institutional email alongside the team name (`Nome da Equipe: ... | Novo E-mail Institucional: ...`).

## Exported Fields in Reports (Interactive Viewer Filters)

This feature allows report administrators to "export" filter fields (`Teams` and `Emails`) on saved reports, making them interactive for any viewer on the report results page without requiring multiple separate reports.

### Core Objectives
- Allow admins to mark `Teams` and/or `Emails` as exported fields when configuring a report filter, with optional custom labels (e.g. "Selecione a Equipe").
- Enable any user with view access to dynamically select different teams or sellers directly at the top of the report results view.
- Support local storage persistence of viewer filter choices so user selections remain intact across page refreshes.

### Key Capabilities
- **Admin Configuration**: Toggle exported status for `Teams` and `Emails` inside `ReportFormPage`, defining custom display header labels.
- **On-The-Fly Overrides**: Interactively override filter values via inline `MultiSelect` components on `ReportResultsPage`.
- **In-Memory Query Execution**: Server-side filter overrides replace the base filter at query time without altering the saved report definition in DynamoDB.
- **State Persistence**: Viewer selection choices are stored in `localStorage` under `report-exports-{filterId}`.
- **Loading & Refetch Experience**: Skeleton loading states while option lists fetch, and overlay spinners over report tables/charts when applying updated filters.

## Inactive User Management & Status Filter

This feature ensures inactive users are strictly excluded from display and counting across all application modules (Teams, Classifications, Contracts, Matriculas), manages user active state during contract lifecycle changes, and adds a status dropdown filter on the Users management page.

### Core Objectives
- Filter out inactive users (`IsActive == false`) from team members, team counts, classification levels, matriculas, and contract seller selection dropdowns.
- Provide a status dropdown filter on the Users page (**Ativos** [Default], **Inativos**, **Todos**) with dynamic header counter updates.
- Automatically end team and classification memberships when a user is disabled.
- Prevent user disabling if the user is the owner of an active matricula with the notice: `"Por favor, defina a matrícula para outro proprietário."`

### Key Capabilities
- **Users Page Dropdown**: Filter users table by Active, Inactive, or All, updating the pagination and dynamic header count.
- **Contract Lifecycle Synchronization**: Automatically manage `IsActive` state when contracts are assigned or unassigned/migrated.
- **Matricula Ownership Protection**: Require reassigning matricula ownership before disabling a user.
- **Automatic Membership Cleanup**: Set `EndDate = DateTime.UtcNow` on active `UserTeams` and `UserClassifications` upon user inactivation.

## Contract Dashboard Cota Field Extraction & Upsert

This feature ensures that compound semicolon-separated `Cota` strings (e.g. `G1;300;X;Customer;1100826650`) imported via the `contractDashboard` template are accurately parsed and preserved across both initial contract creation and subsequent contract updates (upserts).

### Core Objectives
- Automatically decompose compound `Cota` strings into virtual fields (`cota.group`, `cota.cota`, `cota.customer`, `cota.contract`).
- Populate the `Quota` (`Cota`) integer field on new and existing contracts when re-imported via `contractDashboard`.

### Key Capabilities
- **Decomposition**: Parses `parts[1]` from the compound `Cota` column as the numerical quota value.
- **Upsert Persistence**: Ensures `contract.Quota` is updated when existing contracts receive recurring dashboard updates.

## PowerBI Scraping Pipeline

This feature automates the extraction of data from PowerBI for users who do not have access to the ClientSecret/API directly. It provides a robust, professional-grade solution with historical tracking and manual controls.

### Core Objectives
The primary goal is to stabilize the data scraping pipeline by dynamically handling store-specific filters and user-based access control.

### Architecture Overview
- **Scraper Service (`pbi-scraper`)**: A lightweight Node.js microservice that executes the scraping logic using the existing PowerBI extractor engine.
- **Backend API (C#)**: Orchestrates the scraping process, handles manual triggers, and manages configurations.
- **Data Storage**:
  - **SQLite**: Stores scraping configurations and user matricula relationships.
  - **DynamoDB**: Durably logs all scrape history (jobs, status, row counts) using a single-table design.
  - **Local Storage**: Scraped CSV data is temporarily stored locally for auto-import into the main database.

### Key Capabilities
- **Manual Scrapes**: Users (Admin/SuperAdmin) can trigger a scrape on demand for a specific store and matricula.
- **Historical Tracking**: Detailed logs of every scrape execution, accessible via the dashboard.
- **Retry Mechanism**: Ability to manually retry failed scraping jobs.
- **Auto-Import**: Scraped data is automatically imported into the central contracts database after each successful run.
- **Grouped Extraction History by Run**: Extractions are grouped by unique `RunId` execution GUIDs. The history UI presents a summarized list of runs ordered newest-first, showing executor email, matricula, final status summary, and total records. Clicking a run opens a dedicated detail page with filtering capabilities (user, matricula, store, final status). Legacy un-grouped records without a `RunId` are filtered out of the view.
- **Role-Based Access**:
  - **SuperAdmin**: Can view all history, manage configs for any user, and retry any job.
  - **Admin**: Can view their own history and trigger scrapes for their assigned units.

### Future Roadmap
- **Scheduling**: Automated periodic scrapes (e.g., once every 2 days).
- **Auto-Retry**: Systematic retries for intermittent failures with exponential backoff.
- **Credential Management**: Transition from hardcoded tokens to using stored user credentials for dynamic authentication.

## Feature Testing UI (Tester)

We have a UI for testing features, such as email sending.

- **URL Path**: `#/tester` (hash-based navigation)
- **Menu Entry**: None (accessible only via direct URL)
- **Key Capabilities**:
  - **Email Service Test**: Input a user email to trigger the `forgot-password` recovery flow, validating that SMTP/SES connectivity and email templates are working correctly without requiring backend code changes or new test endpoints.

## Saúde das Matrículas Tabs (Monitoring)

This feature structures the matricula health monitoring interface into tabs for easier navigation, grouping, and administrative insight.

### Core Objectives
Improve visibility over matricula data freshness by allowing grouping by team and tracking administrative update activities.

### Key Capabilities
- **Matrículas Tab**: The baseline view displaying all matriculas, their total active contract volume, last update, and status based on age.
- **Equipes Tab**: Displays distinct matriculas grouped by active team membership. Employs lazy Mantine Accordion panels to render high counts efficiently. Teams with no active matriculas are hidden. Group headers show the worst health status of any matricula in that team.
- **Admins Tab**: Tracks administrative actions. Displays all admin users, their total successful imports count, and their last upload timestamp derived from completed `ImportSessions` for the `contractDashboard` template.

## Contracts Interface Settings and Advanced Filters

This collection of features allows administrators and users to customize their contract view and filters, improving both navigation and usability.

### Key Capabilities
- **End Date Filter & Local Validation**: Added end date filter to `ContractsPage`, defaulting to the current date and persisted in `localStorage`. Includes local validation that checks if the `End Date` is earlier than the `Start Date`, displaying an inline error message and preventing redundant API calls.
- **Dynamic Visible Columns Selection**: Users can choose which columns are visible in the contracts table (including the "Cota" column which is off by default) using a Mantine checkboxed modal. Visibility settings are saved to localStorage. Includes a single-click option to restore columns to their default layout.
- **Improved Empty State Messages**: Enhanced the empty state display on `MyContractsPage`. If no contracts are returned while filters (date/matricula) are active, it prompts the user with an improved Portuguese instruction: *"Nenhum contrato correspondente aos filtros aplicados foi encontrado. Você pode limpar os filtros para tentar novamente."* and a clear button to reset filters.

## Import Wizard Contract Number Pre-Validation

This feature detects malformed, blank, or short contract numbers during Step 1 of the Import Wizard before any records are committed to the database.

### Key Capabilities
- **Blank Contract Number Detection**: Automatically scans the `Contrato` column (case-insensitive) in uploaded spreadsheets. If any row is missing a contract number, a red block alert is displayed and advancement to Step 2 is blocked.
- **Short Contract Number Validation**: Identifies contract numbers with 3 or fewer characters (length ≤ 3). Displays an orange alert listing these contracts, blocking progress until the user checks a confirmation checkbox ("Agree").
- **E2E Test Data Generation Helpers**: Includes utility scripts (`create-xlsx-fixtures.js`) to programmatically compile Excel mock spreadsheets with specific validation criteria.

## Wizard Step 2: Duplicate Email Validation

This feature acts as a hard stop to prevent database pollution by rejecting users import when different user names share the same email address.

### Core Objectives
Detect and block imports where multiple user names are associated with the same email in the uploaded `users.xlsx` during Step 2 of the Import Wizard.

### Key Capabilities
- **Backend Validation Check**: Performs a case-insensitive, whitespace-trimmed check grouping user names by email address in the parsed rows.
- **Identical Duplicates Allowed**: Allows multiple rows with the same name and same email, as it is expected that some users might have multiple matriculas.
- **Frontend Red Alert Banner**: Displays a detailed list of duplicate email violations on Step 2 in a red alert block, blocking execution.

## Equipe (Teams) Permission & Scoping

This feature allows Admin users to access and manage their own team (Equipe), while enforcing security boundaries via the RBAC (Access Control) system and scoping API/UI access.

### Key Capabilities
- **RBAC Matrix Control**: Admin access to the Equipes feature is managed via the `teams:manage` permission on the Access Control (`Controle de Acesso`) page. Toggling it ON/OFF controls both backend API access and frontend menu visibility.
- **Hierarchical Team Scoping**: Admins who own a team can see their own team (along with descendant-owned teams) in the list, but teams owned by unrelated Admins or other hierarchies remain completely hidden.
- **REST CRUD Restrictions**: Admin-role users are prohibited from creating new teams (`POST /api/teams` returns 403 Forbidden) and deleting teams (`DELETE /api/teams/{id}` returns 403 Forbidden), regardless of UI settings.
- **Member Management Scoping**: Admins can add or remove members in their team. They are restricted to adding only descendants (children users) or orphaned users (without parent and without active team). Attempting to add users from other hierarchies is blocked at both UI and API levels (returning 400 Bad Request).
- **UI Gating**: The "Nova Equipe" creation button and "Excluir" trash icons are hidden on the Teams page for users with the Admin role.

## User Deactivation and Mandatory Contract Migration

This feature controls deactivation and ensures that user contracts are never left orphaned when a user is deactivated (soft-deleted) or disabled.

### Key Capabilities
- **Admin Deactivation Control**: Admins are granted the `users:delete` permission to deactivate (soft-delete) users. They are restricted in the backend to only deactivating their **direct child/subordinate users** (checked at `DELETE /api/users/{id}`).
- **Mandatory Contract Migration**: If a user being deactivated has active contracts assigned to them, migration to their direct superior is strictly **mandatory**. The user cannot skip migration (the optional check box has been removed from the confirmation modal).
- **Superior Mandatory Guard**: Deactivating a user who has active contracts but **no superior** is blocked. The confirmation modal will render a red blocking Alert preventing the action.
- **Deactivation Form Guard**: The "Usuário Ativo" checkbox in the profile edit form is disabled and documented for users with active contracts, forcing them to proceed via the Excluir/Delete flow where migration is enforced. If bypassed at the API level, the backend `PUT /api/users/{id}` returns a 400 Bad Request error.

## Contract Assignment Scoping and Matricula Guards

This feature enforces user scoping, seller unassignment, and active matricula checks during contract creation and editing.

### Key Capabilities
- **Hierarchical Vendor Scoping**: When an Admin accesses the contract form, the "Vendedor" (Seller) dropdown is restricted to only their descendant users.
- **Seller Unassignment / Clearing**: When editing a contract in `/#/contracts` and selecting "Sem vendedor atribuído" (or clearing the Vendedor field), `PUT /api/contracts/{id}` receives `userId: null` and `matriculaNumber: null`. The backend explicitly clears the seller (`UserInternalId`, `User`) and its associated matricula (`MatriculaId`, `TempMatricula`, `Matricula`), successfully leaving the contract unassigned.
- **Active Matricula Verification**: Displays a prominent Portuguese warning message if the selected seller has no active matriculas: `"Este usuário não possui matrícula, por favor vá em matrícula e atribua uma a ele antes de atribuir este contrato"`. Disables the submit button to block the assignment.
- **Auto-Selection Rules**:
  - If the selected seller has exactly one owner matricula (`isOwner === true`), it is automatically selected in the "Número da Matrícula" dropdown by default.
  - If the seller has more than one owner matricula, no default selection is made to prevent incorrect assignments, requiring the administrator to select one manually.
- **Form Validation Enforcement**: Prevents submitting the form if a seller is selected but no matricula has been selected, displaying an error toast/validation block.

## Active Users Licensing Dashboard

This feature provides a dedicated dashboard for SuperAdmin users to track the number of active users per month and automatically calculate the corresponding licensing cost based on active days and volume pricing tiers.

### Key Capabilities
- **Audit-Log-Based Active Days Calculation**: Counts the exact number of days a user was active (`IsActive == true`) during the selected calendar month by parsing `AuditLogs` for user state changes.
- **Dynamic Tiered Pricing**: Automatically maps the licensed user count (those with active days $\ge$ the threshold) to flat-rate pricing tiers (1–300 users: R$ 28; 301–800 users: R$ 26; >801 users: R$ 20).
- **Flexible Threshold Control**: Allows adjusting the minimum active days threshold (defaulting to 15, configurable in `appsettings.json`).
- **User Exclusion Rule**: Excludes specified accounts (e.g. `superadmin@salesapp.com`) from active count and pricing calculations via `appsettings.json` configuration.
- **Interactive Reports View**: Provides monthly filtering, total licensing costs KPI, active tier highlighting, detailed list of users with active days status, and a CSV export helper.

## Contract "Não Definido" Status

This feature handles unknown contract statuses gracefully during file imports using the `contractDashboard` template, defining them under a new visual-only **"Não Definido"** (Undefined) status.

### Core Objectives
Avoid crashing the entire contract dashboard import pipeline when an unknown status (such as `COBRANCA ADMINISTRATIVA`) is detected, by safely importing it without affecting metrics, sums, or deactivation validations.

### Key Capabilities
- **Fallback Status Mapping**: Unknown status values during import automatically map to the `"NaoDefinido"` status.
- **Traceability of Original Status**: The raw original status string is preserved and saved in the contract's `RawStatus` column.
- **Visual Display & Tooltip**: Shown in `/#/contract` with a neutral gray badge. Hovering over the badge displays a tooltip showing the original status name from the file (e.g., `Status original no arquivo: COBRANCA ADMINISTRATIVA`).
- **Exclusion from Business Logic and Totals**:
  - Excluded from production totals (`totalProduction`).
  - Excluded from active retention calculations (`activeAmount` and `strictActiveAmount`).
  - Excluded from user deactivation checks (contracts with `"NaoDefinido"` status do not block deactivating a user).
- **Import Warning System**: Shows a warning in the import wizard / bulk import results screen specifying which unknown statuses were detected and mapped (e.g., `We detected the status "COBRANCA ADMINISTRATIVA" and we will define it as "Nao definido"`).

## Gamification Fields on ClassificationLevel

This feature enriches the `ClassificationLevel` entity with gamification metadata, enabling administrators to define progression chains, retention targets, and hierarchical minimum-direct-report requirements for each classification tier.

### Key Capabilities
- **Retention Target**: Each level can define an optional retention percentage (0–100%), displayed as an orange badge on the classification card.
- **Next Level (Progression Chain)**: A self-referencing FK (`NextLevelId`) allows building an ordered chain of levels (e.g., Bronze → Silver → Gold). The next-level name is shown as a violet chip on the card.
- **Minimum Direct Rules (#1 and #2)**: Two optional composed rules per level, each specifying:
  - A target classification level that must be directly below (another self-referencing FK)
  - A minimum number of people in that tier (`0` = unlimited, shown as ∞)
  - Displayed as cyan badges on the card when set.
- **Clear/Nullify Logic**: Update requests use explicit `ClearNextLevel`, `ClearMinimumDirect1`, and `ClearMinimumDirect2` boolean flags to explicitly null-out previously set FKs, avoiding ambiguity between "not sending the field" and "clearing it".
- **Database**: All FKs use `SET NULL` on delete — deleting a referenced level does not cascade-delete or block levels that reference it.

## UI Performance Optimization & Caching

This feature optimizes the React client-side application performance, eliminating redundant API requests, parallelizing serial waterfalls, and implementing an in-memory session-scoped Reference Data Cache.

### Core Objectives
Improve UI response times, eliminate redundant load on the backend, and prevent redundant network calls during page navigation or common user actions (such as opening forms).

### Key Capabilities
- **Reference Data Context (`ReferenceDataContext`)**: Serves as a centralized, in-memory cache for long-lived reference data sets (Teams, PVs, Classifications, Matriculas, and all users). Data is fetched once and reused across route navigation.
- **Cache Invalidation on Mutation**: The cache is automatically invalidated when a user performs a write action (Create, Update, or Delete) on Matriculas, Teams, Classification Levels, or PVs. This ensures subsequent fetches retrieve fresh, consistent data.
- **Client-side Search and Filtering (Matriculas)**: Decouples the search debouncer from API requests. The complete list of matriculas is fetched once on mount. 
  - **Comma-Separated Search**: Search input accepts multiple terms separated by commas, checking matches for matricula number or username.
  - **Status Selection Filter**: Introduces active/inactive filtering via a Mantine select dropdown, evaluating validity dates client-side.
  - Done entirely in memory using `useMemo` with no additional API queries.
- **Manual Refresh Actions**: Introduces a manual "Atualizar" (Refresh) button on the Matriculas, Teams, Classifications, and PV management pages, allowing users to explicitly bust the session cache and retrieve fresh data.
- **Contract Form Optimization**: Overhauls `ContractForm` to read from the cache for users, groups, and PVs, completely eliminating up to 3 redundant API calls every time the "Criar/Editar Contrato" modal is opened.
- **Admin Import Model Restriction**: Restricts `BulkImportModal` to hide the template selection dropdown for users with `admin` role, automatically enforcing the `"contractDashboard"` template model as default, while allowing `superadmin` users to still choose other models.
- **Contract Dashboard Parameterized Import Updates**: Enables configurable update behavior when importing existing contracts via the `contractDashboard` template:
  - **Auto-Fill Missing Matrículas**: If an existing contract currently has no matrícula (`MatriculaId == null`) and the imported file row provides a valid matrícula, `MatriculaId` is always automatically populated (treated as an initial fill without triggering change warnings).
  - **Atualizar matrícula em contratos existentes**: Checkbox (default: unchecked/off). Controls whether `MatriculaId` is updated on existing contracts that already have a matrícula assigned. When checked, updates the link and ensures the assigned user is linked in `UserMatricula`.
  - **Atualizar valor total em contratos existentes**: Checkbox (default: checked/on). Controls whether `TotalAmount` is updated on existing contracts.
  - **Atualizar data do contrato**: Checkbox (default: checked/on). Controls whether `SaleStartDate` is updated on existing contracts.
- **Waterfall Fetch Elimination**: 
  - **MyContractsPage**: Parallelizes pending claims retrieval using `Promise.all` instead of a serial `for...of` loop (one query per owned matricula). Also separates date-based filter changes from claims loading.
  - **TeamsPage**: Parallelizes member removal logic using `Promise.all` to execute all removal calls simultaneously.

## Admin Matrícula Filtering and Left Menu Integration

This feature restricts Admin users on the Matrículas page to see only their own owned matrículas, while integrating left menu visibility with the Access Control (`Controle de acesso`) permission system.

### Key Capabilities
- **Access Control Left Menu Visibility**: The "Matrículas" option on the left menu is shown based on the dynamic `matriculas:read` permission (managed via `Controle de Acesso`), rather than being hardcoded to `system:superadmin`.
- **Admin Matrícula Scoping**: Users with the Admin role (role ID 2 / role name "admin") are restricted in both frontend and backend to viewing only their own matrículas (where they are defined as the owner, i.e., `IsOwner == true` and `UserId == currentUserId`).
- **Read-Only Screen for Admin**: Write actions on the Matrículas screen (including the "Nova Matrícula" button, "Importar CSV" button, and table "Ações" column containing edit and delete buttons) are hidden for the Admin role, rendering the page read-only for their own matrículas.
- **SuperAdmin Unchanged**: The SuperAdmin retains full system access to all matrículas, and has full permission to create, import, edit, and delete any matrícula.

## Authentication and Password Overwrite Security Fixes

This feature resolves intermittent and silent login failures for advisors and managers, strengthening password security and stability.

### Key Capabilities
- **Thread-safe Password Generation**: Replaces the non-thread-safe `System.Random` class with `RandomNumberGenerator` from `System.Security.Cryptography` in `PasswordGenerator` to prevent random state corruption and password mismatches under concurrent requests.
- **Accidental Password Overwrite Protection**: Restricts Excel spreadsheet imports so that an existing user's password is only overwritten if they still use the default `"ChangeMe123!"` password, have no password, or have never logged in. Active users with custom passwords will never have their passwords silently overwritten.
- **Active RefreshToken Check**: Identifies users who have never logged into the system by querying the database for active RefreshTokens, allowing safe conditional password overwrites without requiring a new database schema migration.
- **Separate Inactive User Check**: Distinguishes between incorrect passwords and deactivated users during authentication, preventing active session validation from returning misleading "invalid credentials" messages for disabled accounts.

## Equipe — Usuários Disponíveis Bug Fix

Fixes a production bug where some users (including admin's direct children and all users visible to superadmin) were silently missing from the "Usuários Disponíveis" left-column in the Equipe (Team) management modal.

### Root Causes Fixed
- **Pagination Truncation (Bug 1):** `fetchAllUsers` in `ReferenceDataContext` called `getUsers(1, 1000)` — a single fixed page. Any users beyond position 1000 (sorted by role then active status) were silently dropped from `allUsers`, making them invisible even for superadmin.
- **Missing Server-Side `IsActive` Filter (Bug 2):** `UserRepository.GetAllAsync` returned both active and inactive users. Inactive users wasted pagination slots, reducing the effective capacity of the 1000-user page and crowding out valid active users.
- **Admin BFS Broken by Truncation (Bug 3):** The client-side BFS in `TeamMembersModal.tsx` traverses `allUsers` to find children by `parentUserId`. When a first-level child was beyond position 1000 they were absent from `allUsers`, so the BFS never visited them.

### Changes
- **`GET /api/users`:** New `activeOnly=true` query param. When set, `UserRepository.GetAllAsync` prepends a `.Where(u => u.IsActive)` filter server-side before pagination, eliminating wasted slots.
- **`fetchAllUsers` (ReferenceDataContext):** Now loops pages (`pageSize=1000`) until `accumulated.length >= totalCount`, guaranteeing all users are fetched regardless of total count. Passes `activeOnly=true` to reduce payload size.
- **`apiService.getUsers`:** New optional `activeOnly` parameter appended to query string when `true`.

### Integration Tests Added
Four new tests in `TeamsControllerIntegrationTests.cs`:
1. `GetUsers_AsSuperadmin_ShouldReturnAllActiveUsers` — verifies active users appear and inactive are excluded with `activeOnly=true`.
2. `GetUsers_WithoutActiveOnlyFilter_ShouldIncludeInactiveUsers` — documents the pre-fix behaviour (inactive users returned without `activeOnly`).
3. `GetUsers_PaginationTruncation_TotalCountExceedsReturnedItems` — proves truncation occurs when `pageSize < totalCount`.
4. `GetUsers_AsAdmin_DirectChildrenAppearWithCorrectParentUserId` — verifies admin's direct children appear with correct `parentUserId` so client BFS resolves them.

## UI Copy Enhancements

Provides clearest contextual language in UI screens to eliminate user confusion and support requests.

### Key Changes
- **Import Wizard Inconsistency Alert:** Renamed the alarming "Inconsistências no Cadastro de Vendedores Detectadas" alert title to "Resumo de Atribuições por Matrícula" and updated description copy to clearly explain existing assignments.
- **My Contracts Matrícula Helper:** Added dynamic explanation text in the contract assignment modal's Matrícula field (e.g. *"A matrícula identifica você como vendedor responsável pelo contrato 123123123."*), helping users understand the concept of a Matrícula when claiming or registering contracts.

## Outlier Amount Detection — Contract Template Import

Detects ambiguously formatted values in the **Total** column during contract template import (Step 1 scan), preventing silent data corruption where `80.000.00` would be misread as R$ 8,000,000.

### Problem
Users occasionally type values with two dots and no comma (e.g. `80.000.00`), intending R$ 80,000.00. The Brazilian currency parser strips all dots and produces R$ 8,000,000 — silently, with no error.

### Detection Logic
- During Step 1 file scan, every row's Total column value is inspected for the ambiguous pattern: **2+ dots and 0 commas**.
- All unambiguous Total values (clear Brazilian `1.000,00` or US `1,000.00` formats) are collected to compute the **file median**.
- For each ambiguous value, two interpretations are generated:
  - **A** — last dot treated as decimal separator (e.g. `80.000.00` → R$ 80,000.00)
  - **B** — all dots treated as thousand separators (e.g. `80.000.00` → R$ 8,000,000.00)
- The interpretation **closest to the file median** is selected as "most likely correct".

### User Experience
- A yellow **"Valores com Formato Ambíguo no Campo Total"** alert appears in Step 1 with:
  - Formatting guidance (correct vs. incorrect examples using `Code` blocks)
  - A table listing: row number, raw value, likely interpretation (highlighted), alternative interpretation
  - The file median displayed as context
- The warning is **non-blocking** — users can still proceed with the import.
- Up to 50 ambiguous values are shown.

### Key Files
- `ImportPreviewResponse.cs` — added `OutlierAmounts` list with `OutlierAmountEntry` record
- `WizardService.cs` — outlier detection + median computation + `TryParseUnambiguousCurrency` helper
- `ImportWizardPage.tsx` — new alert UI with table and formatting guidance

## Agnostic Request and Approval Pipeline

This feature provides a comprehensive, domain-agnostic request and approval pipeline (`#/requests`), enabling users across roles to submit data modification requests and allowing authorized approvers (Admins and SuperAdmins) to review and act on them with one-step immediate execution.

### Core Objectives
Allow users to request operational changes (such as parent email changes or new matriculas) without giving them direct edit permissions, while consolidating all pending requests into a centralized management dashboard for approvers with "Sim" (Approved), "Não" (Rejected with reason), and "Depois" (Later / Pending retention) options.

### Initial Request Types Supported
1. **Change Parent Email (`ChangeParentEmail`)**: Standard users or managers request updating their superior (`ParentUserId`) by specifying the target email.
2. **User Request Matricula (`RequestMatricula`)**: Standard users or managers request using their manager's matricula number (`"Solicitar o uso da matrícula do gestor"`).
3. **Admin Request Matricula (`AdminRequestMatricula`)**: Users or Admins request creation/assignment of a matricula that they will own (`IsOwner = true`). SuperAdmins, parent Admins in the user's hierarchy, and existing matricula owners can approve this request. Approving automatically transfers ownership by setting `IsOwner = false` on any previous owner.
4. **Request Admin Role (`RequestAdminRole`)**: Non-admin users request promotion to the Admin role (`"Solicitação de Perfil Administrador (Role Admin)"`). SuperAdmins and parent Admins can approve this request.
5. **Request Classification Level (`RequestClassificationLevel`)**: `user` and `admin` roles request assignment to a classification level (`"Solicitação de Nível de Classificação"`). Requires a mandatory start date and auto-closes any previous active level on approval.

### Approver Actions
- **Sim / Aprovar (Yes)**: One-step immediate approval. Executes the underlying model update on the server (e.g. re-parenting user, creating/linking matricula, updating RoleId to Admin, assigning classification level, transferring matricula ownership) and marks status as `Approved`.
- **Não / Rejeitar (No)**: Rejects the request, recording an optional rejection reason comment for the requester to view.
- **Depois (Later)**: Postpones decision, leaving the request in `Pending` status to be revisited later.

### Access Control and Scoping
- **SuperAdmin**: Sees all system pending requests and can approve/reject any request type.
- **ChangeParentEmail**: If the target `parentEmail` is an Admin, **only** that designated `parentEmail` user and SuperAdmins can see, approve, or reject the request.
- **RequestMatricula & AdminRequestMatricula**: SuperAdmins, the user's parent Admin(s) in the hierarchy, and current matricula owners can see, approve, or reject the request.
- **RequestAdminRole**: SuperAdmins and the user's parent Admin(s) in the hierarchy can see, approve, or reject.
- **RequestClassificationLevel**: SuperAdmins and the user's parent Admin(s) in the hierarchy can see, approve, or reject.
- **Left Menu Integration**: Shows a "Solicitações" item with a dynamic badge displaying the current count of pending requests for approvers.

### Key Files Created / Modified
- `ApprovalRequest.cs` — Entity model with `RequestType`, `RequesterId`, `ApproverId`, `Status`, `PayloadJson`, `ApproverComment`.
- `ApprovalDTOs.cs` — Request/response DTOs and typed payload structures.
- `IApprovalService.cs` & `ApprovalService.cs` — Business logic, permission checks, and entity mutators.
- `ApprovalRequestsController.cs` — REST endpoints (`POST /api/approval-requests`, `GET /pending`, `GET /mine`, `POST /{id}/resolve`).
- `RequestsPage.tsx` & `RequestsPage.css` — Tabbed UI for pending approval management and user request tracking.
- `MyProfilePage.tsx` & `MatriculasPage.tsx` — Contextual shortcut buttons to open request modals.

## Environment-Gated Google Analytics

Provides production-only Google Analytics tracking by leveraging a build-time environment variable to prevent local development environments, local Docker instances, and E2E test suites from polluting production tracking analytics.

### Key Capabilities
- **Build-Time Variable Injection**: Utilizes `REACT_APP_GA_TRACKING_ID` to supply the Google Analytics Measurement ID.
- **Auto-Disable on Empty Variable**: The initialization service (`analyticsService.ts`) automatically exits if the environment variable is not defined or is left empty, preventing any tracking code from running or script files from loading in local/E2E environments.
- **Docker and CI/CD Pipeline Integration**: Configured in `docker-compose.yml`, `Dockerfile.client`, and `.github/workflows/deploy.yml` to support building the production image in Docker containers locally or through GitHub Actions.

### Key Files Created / Modified
- `analyticsService.ts` — Conditional analytics loader service.
- `index.html` — Removed static analytics scripts.
- `docker-compose.yml` — Added client service build-arg parameter.
- `Dockerfile.client` — Added client container build parameter mapping.
- `deploy.yml` — Configured GitHub Actions build pipelines.

## User Role Access to Solicitações & RBAC Integration

Grants users with the `User` role access to the `Solicitações` page to track their submitted requests ("Minhas Solicitações") and integrates `requests:read` into the Access Control (RBAC) matrix.

### Key Capabilities
- **RBAC Matrix Integration**: Registered `requests:read` permission in `DbSeeder.cs` and assigned it to `SuperAdmin`, `Admin`, and `User` roles by default. Can be enabled/disabled per role on the Access Control (`#/access-control`) page.
- **Menu NavLink Permission Guard**: Wrapped the `Solicitações` link in `Menu.tsx` with `hasPermission('requests:read')` so visibility dynamically reflects the user's role permissions.
- **Non-Approver Default View**: In `RequestsPage.tsx`, users with non-approver roles (`user`) land directly on the "Minhas Solicitações" tab.

## Frontend Search Input Whitespace Trimming

Trims leading and trailing whitespace from search inputs across all frontend pages and modals (Users, Teams, Classifications, Matrículas, Contracts, Access Control, Requests, Monitoring, Reports, etc.), ensuring searches with accidental spaces match correctly while preserving internal spaces between words.

### Key Capabilities
- **Automatic Edge Trimming**: All search filter conditions and API query parameters evaluate `searchQuery.trim()`, stripping accidental leading or trailing spaces.
- **Internal Whitespace Preservation**: Preserves spaces within multi-word search phrases (such as first and last names, e.g. `"João Silva"`).
- **Universal Application**: Standardizes search query handling across list pages, modals, selection dropdowns, and monitoring dashboards.

## User Classification Modal UX Parity & Admin Scoping (2026-07-28)

Aligns the user classification level members modal with the Teams modal UX: wider modal (`size="85%"`), column order swap (Atribuir Novos Membros on the left, Membros Ativos on the right), search filter in Membros Ativos, click-to-add user assignment, and admin hierarchy scoping (BFS subordinate user pool).

### Key Capabilities
- **Column Swap & Layout**: Placed "Atribuir Novos Membros" on the left column and "Membros Ativos" on the right column.
- **Wider Modal Window**: Increased modal dialog size to 85% width matching the Teams modal styling.
- **Search in Active Members**: Added search input (`IconSearch`) in "Membros Ativos" to quickly filter assigned level members by name or email.
- **Click-to-Add Flow**: Single-click user card assignment (removing checkboxes and bulk submit button) applying selected start/end dates immediately.
- **Admin Hierarchy Scoping**: Reused BFS subordinate tree resolution from `TeamMembersModal` so `Admin` users only see their direct and indirect subordinates in the user assignment list, while `SuperAdmin` users see all active users.

### Key Files Created / Modified
- `client/sales-dash/src/components/Menu.tsx` — Authorized `Admin` and `SuperAdmin` roles to see `Níveis de Classificação` link in the left menu.
- `client/sales-dash/src/components/ClassificationsPage.tsx` — Updated modal layout, user pool BFS scoping, search on active members, and click-to-add handler.
- `client/sales-dash/src/components/ClassificationsPage.css` — Modal grid adjustments.
- `client/e2e-test/e2e/classification_management.spec.ts` — Updated E2E tests to match click-to-add interaction.
- `client/e2e-test/e2e/classification_members_modal.spec.ts` — Added dedicated E2E test spec for classification members modal UX and Admin menu access.

## Consolidar Usuários Duplicados (Batch User Merge) (2026-07-31)

Adds a new "Consolidar Usuários" tab to the `/#/batch` page for SuperAdmin users to consolidate duplicated user accounts into a single main account.

### Key Capabilities
- **Bulk Pair Format Support**: Accepts multiple email pairs per line separated by comma (`email1,email2`), space (`email1 email2`), or tab (`email1\temail2`), where `email1` is the main/survivor user and `email2` is the duplicate user.
- **Complete Relationship Migration**: Re-links all contracts (`UserInternalId`), matricula relationships (`UserMatriculas`), child hierarchy users (`ParentUserId`), and team memberships (`UserTeams`) from `email2` to `email1`.
- **Matricula Ownership Preservation**: Retains contract-to-matricula references. If `email1` does not have a link to a matricula owned/used by `email2`, the link is transferred; if `email1` already links to the matricula, ownership (`IsOwner`) is transferred if applicable and duplicate links are cleaned up.
- **Parametrized Duplicate Deactivation**: Provides a `Desativar usuário duplicado (email2) ao concluir?` toggle (disabled by default) to optionally set `IsActive = false` on `email2`.
- **Dry-Run Preview**: Offers a "Pré-visualizar Consolidação" step before committing changes to inspect item counts and validate emails.

### Key Files Created / Modified
- `SalesApp.Api/DTOs/BatchDTOs.cs` — Added `MergeUserPair`, `MergeUsersRequest`, `MergeUserPairResult`, `MergeUsersResult`.
- `SalesApp.Api/Controllers/BatchController.cs` — Added `POST /api/batch/users/merge` endpoint.
- `client/sales-dash/src/services/apiService.ts` — Added `batchMergeUsers` API client method & interfaces.
- `client/sales-dash/src/components/BatchPage.tsx` — Added third tab "Consolidar Usuários" with pair parser, toggle, preview table, and confirmation logic.
- `client/e2e-test/e2e/batch_merge_users.spec.ts` — Added Playwright E2E test spec for batch user merge.

## Consolidar Matrículas Duplicadas (Batch Matricula Merge) (2026-07-31)

Adds a new 4th tab "Consolidar Matrículas" to the `/#/batch` page for SuperAdmin users to consolidate duplicated matricula numbers (e.g. `02123` and `2123` or `MAT-001` and `MAT-002`) into a single main matricula.

### Key Capabilities
- **Bulk Pair Format Support**: Accepts multiple matricula pairs per line separated by comma (`mat1,mat2`), space (`mat1 mat2`), or tab (`mat1\tmat2`), where `mat1` is the main/survivor matricula and `mat2` is the duplicate matricula.
- **Link & Contract Migration**: Re-links all `UserMatricula` records and `Contract.MatriculaId` foreign key references from `mat2` to `mat1`.
- **Ownership Preservation**: Preserves `IsOwner = true` status on `UserMatriculas` links. If either `mat1` or `mat2` has ownership for a user, the merged link for `mat1` retains `IsOwner = true`.
- **Parametrized Duplicate Row Deletion**: Provides an `Excluir matrícula duplicada (mat2) ao concluir?` toggle (disabled by default). When enabled, deletes the duplicate `Matricula` record from the database after verifying zero remaining references.
- **Dry-Run Preview**: Offers a "Pré-visualizar Consolidação" simulation step to inspect user link and contract counts before executing changes.

### Key Files Created / Modified
- `SalesApp.Api/DTOs/BatchDTOs.cs` — Added `MergeMatriculaPair`, `MergeMatriculasRequest`, `MergeMatriculaPairResult`, `MergeMatriculasResult`.
- `SalesApp.Api/Controllers/BatchController.cs` — Added `POST /api/batch/matriculas/merge` endpoint.
- `client/sales-dash/src/services/apiService.ts` — Added `batchMergeMatriculas` API client method & interfaces.
- `client/sales-dash/src/components/BatchPage.tsx` — Added 4th tab "Consolidar Matrículas" with pair parser, deletion toggle, preview table, and execution confirmation logic.
- `SalesApp.IntegrationTests/Users/BatchControllerIntegrationTests.cs` — Added integration tests for matricula merge authorization, dry-run, execution, ownership preservation, and deletion.
- `client/e2e-test/e2e/batch_merge_matriculas.spec.ts` — Added Playwright E2E test spec.

## Coluna de Última Atualização na Página de Matrículas (2026-08-03)

Exibe a informação da última atualização da matrícula (data/hora e tempo relativo) em uma nova coluna na tabela da página de Matrículas (`/#/matriculas`), com tooltip explicativo visível para todos os usuários.

### Key Capabilities
- **Última Atualização Embutida no Backend**: O DTO `UserMatriculaResponse` inclui o campo `LastUpdate`, calculado via consulta agregada `MAX(Contract.UpdatedAt)` sobre contratos ativos (excluindo o status "desistente"), reutilizando a mesma lógica da tela de Monitoramento.
- **Visualização Completa para Todos os Usuários**: A coluna é exibida para todos os papéis de usuário (`User`, `Admin`, `SuperAdmin`).
- **Tooltip Informativo no Cabeçalho**: Apresenta o texto de auxílio ao passar o cursor sobre o cabeçalho da coluna: *"Esta é a última vez que esta matrícula foi atualizada"*.
- **Formatação Dupla e Fallback**: Mostra a data/hora exata (`DD/MM/YYYY HH:mm`) na primeira linha e a idade relativa (ex.: *"há 2 horas"*) na segunda linha em português (`pt-br`). Exibe `"Nunca"` para matrículas sem histórico de contratos.

### Key Files Created / Modified
- `SalesApp.Api/DTOs/UserMatriculaResponse.cs` — Adicionado o campo `public DateTime? LastUpdate`.
- `SalesApp.Api/Repositories/IUserMatriculaRepository.cs` — Declarado o método `GetLastUpdateByMatriculaNumberAsync()`.
- `SalesApp.Api/Repositories/UserMatriculaRepository.cs` — Implementada a busca agregada de `MAX(UpdatedAt)` por número de matrícula em `Contracts`.
- `SalesApp.Api/Controllers/UserMatriculasController.cs` — Atualizados os endpoints GET (`GetAll`, `GetById`, `GetByUserId`) para preencher `LastUpdate` na resposta.
- `client/sales-dash/src/services/apiService.ts` — Adicionada a propriedade `lastUpdate?: string` na interface `UserMatricula`.
- `client/sales-dash/src/components/MatriculasPage.tsx` — Adicionada a coluna "Última Atualização" com Tooltip Mantine, formatação `dayjs` (`pt-br`) e tratamento do estado vazio `"Nunca"`.

## Importação de Contratos DESISTENTE no Template ContractDashboard (2026-08-03)

Permite a importação de contratos com status "DESISTENTE" quando utilizado o template de importação `contractDashboard`, mantendo esses contratos ocultos por padrão em todas as listas/consultas do sistema, permitindo que SuperAdmins os visualizem através do filtro de status de contratos.

### Key Capabilities
- **Enum Status `Desistente`**: Adicionado o valor `Desistente` ao enum `ContractStatus` e atualizado o mapeamento canônico no `appsettings.json`.
- **Importação Direta sem Warning**: Removida a trava/descarte de linhas com status "DESISTENTE" no loop de importação do `contractDashboard` (`ImportExecutionService.cs` e `WizardService.cs`). O alerta de contratos descartados é ocultado ao utilizar o template.
- **Ocultação Padrão e Filtro de SuperAdmin**: Contratos desistentes continuam ocultos em todas as consultas, estatísticas e listagens gerais do sistema. SuperAdmins têm permissão para selecionar o status "Desistente" no filtro de contratos da página `/#/contracts` para visualizá-los.
- **Badge de Status**: Componente `ContractStatusBadge.tsx` atualizado com o rótulo e estilo visual para o status `Desistente`.

### Key Files Created / Modified
- `SalesApp.Api/Models/ContractStatus.cs` — Adicionado o valor `Desistente` ao enum `ContractStatus` e ao parser `FromApiString`.
- `SalesApp.Api/Attributes/ValidContractStatusAttribute.cs` — Incluído `Desistente` nos status válidos da API.
- `SalesApp.Api/appsettings.json` — Criado mapeamento canônico `"Desistente": ["Desistente", "DESISTENTE"]`.
- `SalesApp.Api/Services/ImportExecutionService.cs` — Removido o skip block de DESISTENTE no loop do `contractDashboard`.
- `SalesApp.Api/Services/WizardService.cs` — Mapeado "DESISTENTE" para "Desistente" e removida sinalização de warning no pré-validador.
- `SalesApp.Api/Repositories/IContractRepository.cs` e `ContractRepository.cs` — Adicionados parâmetros `statuses` e `isSuperAdmin` permitindo a SuperAdmin consultar desistentes ao filtrar explicitamente.
- `SalesApp.Api/Controllers/ContractsController.cs` — Adicionado suporte ao parâmetro de consulta `statuses` e verificação de permissão de SuperAdmin.
- `client/sales-dash/src/shared/ContractStatusBadge.tsx` — Adicionada cor, rótulo e opção de status para `Desistente`.
- `client/sales-dash/src/services/contractService.ts` — Adicionado o parâmetro `statuses` na função `getContracts`.
- `client/sales-dash/src/components/ContractsPage.tsx` — Adicionado filtro de status na barra de filtros da página de contratos, restringindo a opção "Desistente" para SuperAdmins.

## Playwright Shared Authentication (storageState) (2026-08-05)

Acelera a execução dos testes E2E Playwright via reutilização de sessões autenticadas (`storageState`), eliminando o login repetitivo via formulário UI em cada spec.

### Key Capabilities
- **Global Setup (`global-setup.ts`)**: Executa uma única vez antes de toda a suíte E2E, realizando o login dos usuários padrão (`superadmin@salesapp.com` e `admin@salesapp.com`) e armazenando os tokens/cookies em arquivos de estado JSON (`.auth/superadmin.json`, `.auth/admin.json`).
- **Playwright Config (`playwright.config.ts`)**: Configura `globalSetup` e aplica `storageState: '.auth/superadmin.json'` padrão para os projetos (`tear-1`, `tear-2`, `tear-3`).
- **Helper Reutilizável (`auth.ts`)**: Centraliza rotinas de login e credenciais padrão para testes com logins dinâmicos.
- **Spec Direct Navigation**: Permite que as specs naveguem diretamente para suas telas alvo (`await page.goto('/#/import-wizard')`) sem preencher o formulário de login repetidamente.
- **Exceção para `login.spec.ts`**: Mantém o contexto limpo sem `storageState` para validar explicitamente a interface e o fluxo do formulário de login.

## Playwright Sub-Tear Parallel Architecture (2026-08-06)

Otimização de paralelismo horizontal para a suíte E2E do Playwright, dividindo os gargalos `tear-2` (20 specs) e `tear-3` (31 specs) em sub-tears paralelos (`tear-2a-import`, `tear-2b-roles`, `tear-3a-hierarchy`, `tear-3b-admin`) executadas simultaneamente.

### Key Capabilities
- **Sub-Tear Splitting (`playwright.config.ts`)**:
  - `tear-2a-import` & `tear-2b-roles` dependem unicamente de `tear-1-setup-and-import` e executam em paralelo.
  - `tear-3a-hierarchy` & `tear-3b-admin` dependem dos dois sub-tears do tear-2 e executam em paralelo após a conclusão do tear-2.
- **Worker Allocation**: Aumentado o número de workers simultâneos de 2 para 4.
- **Data Isolation**: Specs agrupadas por afinidade de dados para prevenir colisões de chaves de banco ou usuários concorrentes.

## Integration Tests Parallel Collections (2026-08-06)

Otimização de paralelismo horizontal para a suíte de testes de integração .NET, dividindo a collection única sequencial `Integration Tests` em 4 collections isoladas por domínio com bancos SQLite dedicados.

### Key Capabilities
- **Collection Splitting (`IntegrationTestsCollection.cs`)**:
  - `Contracts Tests`: Testes da pasta `Contracts/` e `DatabaseSeedingTests.cs` (banco `SalesApp.Contracts.Tests.db`).
  - `Imports Tests`: Testes da pasta `Imports/` (banco `SalesApp.Imports.Tests.db`).
  - `Users Tests`: Testes da pasta `Users/` (banco `SalesApp.Users.Tests.db`).
  - `Misc Tests`: Testes de `Classifications`, `UserMatriculas`, `Roles`, `PointOfSale`, `ReportFilters`, etc. (banco `SalesApp.Misc.Tests.db`).
- **Parallel Assembly Execution (`AssemblyInfo.cs`)**:
  - Removido `DisableTestParallelization = true` e ativado `[assembly: CollectionBehavior(MaxParallelThreads = 4)]`.
- **Isolation Guarantee**: Cada collection possui uma instância isolada de `TestWebApplicationFactory` com seu próprio arquivo de banco SQLite, prevenindo conflitos de escrita e travamento de DB.

## Contract Dashboard Import - Unmapped Columns Warning Suppression (2026-08-07)

Remoção do aviso `"Colunas não mapeadas detectadas na origem: ..."` especificamente durante a importação em lote do Dashboard de Contratos (`contractDashboard`).

### Key Capabilities
- **Selective Suppression (`ImportExecutionService.cs`)**: O aviso de colunas não mapeadas é omitido de `result.Warnings` apenas no fluxo do `ExecuteContractDashboardImportAsync`.
- **Warning Retention**: Outros avisos durante a importação do dashboard (ex: mapeamento de status, matrículas e valor total ausente) permanecem ativos, assim como os avisos de colunas não mapeadas em importações padrão de contratos (`ExecuteContractImportAsync`) e usuários (`ExecuteUserImportAsync`).

## Contracts Page - Data da Última Atualização Column (2026-08-06)

Adicionada a coluna "Data da última atualização" na página de gerenciamento de contratos (`ContractsPage`), permitindo aos usuários visualizar quando um contrato foi atualizado.

### Key Capabilities
- **Togglable Column**: Oculta por padrão (`lastUpdated: false`), podendo ser ativada/desativada no modal "Colunas".
- **Data Source**: Utiliza o campo `updatedAt` retornado pela API na resposta de contratos.

## Store Entity & Team-Store Relationship (2026-08-07)

Criação da entidade **Store** (Loja) com CRUD completo, tela de gerenciamento (`/#/stores`) nos moldes da página de Matrículas, e associação de cada Equipe a uma Loja com restrição de permissão de edição por perfil.

### Key Capabilities
- **Entidade Store**: Atributos `Name` (único, max 200), `State` (sigla de 2 caracteres dos estados do Brasil, ex.: `PR`, `SC`, `SP`), `IsActive` (padrão true), `CreatedAt` e `UpdatedAt`.
- **Relacionamento Team-Store**: Cada equipe possui o campo opcional `StoreId`. Exclusão de uma loja desvincula (limpa `StoreId = null`) as equipes associadas sem excluí-las (`DeleteBehavior.SetNull`).
- **Controle de Acesso à Tela de Lojas**: A navegação e o gerenciamento da tela de Lojas (`/#/stores`) são restritos ao perfil `SuperAdmin` (permissão `system:superadmin`).
- **Endpoint Público de Seleção de Lojas**: Endpoint `GET /api/stores/all` acessível para todos os usuários autenticados para popular dropdowns de seleção de loja.
- **Permissão de Edição da Loja na Equipe**: A alteração do campo de Loja de uma Equipe na API (`PUT /api/teams/{id}`) e na interface é permitida **exclusivamente** para o perfil `SuperAdmin` ou para o **Admin proprietário (Owner)** daquela equipe. Para os demais usuários, o campo é exibido em modo leitura sem permissão de alteração.
- **Interface Visual**:
  - Tela `/#/stores` com busca em tempo real por nome/estado, filtro de status ativo/inativo, tabela informativa de criação/atualização e modal para criação/edição com seletor dos 27 estados do Brasil.
  - Coluna "Loja" na página de Equipes (`/#/teams`) e seletor no modal de gerenciamento de membros da equipe.

### Key Files Created / Modified
- `SalesApp.Api/Models/Store.cs` — Classe do modelo de entidade de banco de dados `Store`.
- `SalesApp.Api/Models/StoreConstants.cs` — Renomeada a classe estática legada para `StoreConstants`.
- `SalesApp.Api/Models/Team.cs` — Adicionado `StoreId` e a propriedade de navegação `Store`.
- `SalesApp.Api/Data/AppDbContext.cs` — Configurado o `DbSet<Store>`, a chave única de nome e o relacionamento `Team -> Store`.
- `SalesApp.Api/Migrations/20260807170000_AddStoresTable.cs` — Migração para criação da tabela `Stores` e chave estrangeira em `Teams`.
- `SalesApp.Api/DTOs/StoreDTOs.cs` — DTOs de criação, atualização e resposta de loja.
- `SalesApp.Api/Repositories/IStoreRepository.cs` e `StoreRepository.cs` — Repositório de dados para a entidade `Store`.
- `SalesApp.Api/Controllers/StoresController.cs` — Endpoints REST CRUD de lojas e endpoint público `/api/stores/all`.
- `SalesApp.Api/Controllers/TeamsController.cs` — Atualizado `UpdateTeam` e `MapToTeamResponse` para gerenciar permissões de edição da loja por perfil.
- `client/sales-dash/src/services/apiService.ts` — Métodos cliente e interfaces de API para `Store` e `Team`.
- `client/sales-dash/src/components/StoresPage.tsx` — Interface React completa para gerenciamento de lojas.
- `client/sales-dash/src/components/TeamsPage.tsx` — Exibição da coluna "Loja" na tabela de equipes.
- `client/sales-dash/src/components/TeamMembersModal.tsx` — Dropdown de seleção de loja na equipe com validação de perfil.
- `client/sales-dash/src/App.tsx` e `Menu.tsx` — Rota `/#/stores` e item no menu lateral para SuperAdmin.
- `SalesApp.IntegrationTests/Stores/StoresControllerIntegrationTests.cs` — Suíte de testes de integração backend.
- `client/e2e-test/e2e/stores_crud.spec.ts` — Especificação de testes E2E com Playwright.

## PowerBI Scraper - In-Memory Token Caching, Auto Re-Auth & Multi-Month Date Range Scraping (2026-08-17)

Provides in-memory token caching per matrícula, automatic re-authentication upon encountering HTTP 401/402/403 token expiration (with up to 3 retries), and support for multi-month date range extractions (`SCRAPE_DATES="2026-02,2026-03,2026-04"`).

### Key Capabilities
- **In-Memory Token Cache (`tokenManager.js`)**: Caches Avapro Bearer JWT (`avaJwt`) and PowerBI query tokens (`MWCToken`) in memory per matrícula. Subsequent extractions for the same matrícula reuse the cached token, eliminating Puppeteer browser launch overhead (~0s auth time, ~4s query execution).
- **Automatic Re-Authentication on Expiration (`extractor.js`)**: If PowerBI returns HTTP 401, 402, or 403 (token expired/invalid) during query execution, the system automatically invalidates the cached token, launches Puppeteer once to obtain fresh tokens, updates the cache, and seamlessly retries the query (up to 3 max retries).
- **Immediate Failure on Bad Credentials**: Clear authentication failures (`wrong-password` or invalid credentials) bypass retry loops and fail immediately to prevent account lockouts.
- **Multi-Month Date Range Scraping**: Supports array or comma-separated date range inputs (`SCRAPE_DATES="2026-02,2026-03,2026-04"`). Month 1 authenticates and caches tokens; Month 2 and Month 3 reuse the cached token in sequence, returning combined results and CSVs.

### Key Files Created / Modified
- `pbi-scraper/tokenManager.js` — In-memory token cache store (`Map<matricula, { avaJwt, pbiToken }>` with get/set/invalidate/clear helpers).
- `pbi-scraper/auth.js` — Integrated `tokenManager` and added `getOrFetchTokens` wrapper to return cached tokens or perform Puppeteer login on cache miss/force refresh.
- `pbi-scraper/extractor.js` — Implemented `isAuthErrorStatus` detection and `scrapeWithReauth` retry loop (up to 3 retries on 401/402/403).
- `pbi-scraper/server.js` — Added multi-month date range parser (`normalizeScrapeDates`), updating `/jobs` to process batch ranges reusing cached tokens.
- `pbi-scraper/scratch/test-range.js` — CLI test script for verifying multi-month extraction speed and auto-reauth behavior (`SCRAPE_DATES="2026-02,2026-03,2026-04"`).

## PowerBI Scraper - Auto-Detect Store (Loja) from AVA PRO (2026-08-17)

Automates store (Unidade / Loja) detection directly from the AVA PRO portal header after login, eliminating store filter mismatch errors in PowerBI DAX queries.

### Key Capabilities
- **Configurable Max Months Ago (`appsettings.json` & `ScrapeController.cs`)**: Added `PbiScraper:MaxMonthsAgo` setting (default `15`). Clamps historical scrape start dates to a maximum of 15 months ago (e.g., 20 months ago clamps to 15 months ago, while 4 months ago stays 4 months ago).
- **Automated Store DOM Extraction (`auth.js`)**: Upon login, Puppeteer inspects `[data-testid="select_loja"] [data-slot="value"]` (or header fallbacks) to capture the exact store name string (e.g. `BALNEARIO CAMBORIU - SC`).
- **DAX Query Filter Override (`extractor.js`)**: Automatically overrides DAX query filters (`nm_unidade_bi_original`) with the captured store name to guarantee 100% query execution accuracy.
- **Contract Status Column Fix (`extractor.js` & `appsettings.json`)**: Replaced non-existent `nm_situacao_cobranca` property with the dataset property `status_cota` in DAX payload generation (`buildPayload2`), mapping `Status Cota` / `status_cota` / `Situação cobrança` aliases to `Status` in `ScrapeImportMappings`.
- **Conditional SQLite Auto-Update (`ScrapeController.cs` & `ScrapeOrchestrator.cs`)**: Auto-populates `ScrapeConfig.Store` in SQLite only when the database field is currently null or empty.
- **Optional Store Selection UI (`ScrapeDashboard.tsx`)**: Unidade (Store) field in account setup is optional and defaults to `"Tentar selecionar automaticamente"`.

### Key Files Modified
- `pbi-scraper/auth.js` — Added DOM extraction for store from `[data-testid="select_loja"] [data-slot="value"]` after login.
- `pbi-scraper/tokenManager.js` — Cached `detectedStore` along with JWT & PBI tokens per matricula.
- `pbi-scraper/extractor.js` & `pbi-scraper/server.js` — Overrode DAX queries with `detectedStore` and returned it in callbacks and test-auth APIs.
- `SalesApp.Api/Models/ScrapeConfig.cs` — Made `Store` property nullable.
- `SalesApp.Api/Controllers/ScrapeController.cs` & `ScrapeOrchestrator.cs` — Handled optional store requests and persisted `detectedStore` to DB when current `Store` is null.
- `client/sales-dash/src/components/Scrape/ScrapeDashboard.tsx` — Added `"Tentar selecionar automaticamente"` as default store option.

## Dashboard Import - Upsert Robustness & Contract Number Normalization (2026-08-24)

Fixes `SQLite Error 19: UNIQUE constraint failed: Contracts.ContractNumber` during contract dashboard imports (`contractDashboard`) by unifying contract number extraction, normalizing leading zeros at write and lookup times, making in-memory lookups case/format insensitive, and clearing EF Core change trackers on failure.

### Key Capabilities
- **Contract Number Normalization at Storage Time (`ContractRepository.cs`)**: `CreateAsync` and `CreateBatchAsync` strip leading zeros and whitespace using `NormalizationUtils.NormalizeNumber` before inserting new contracts into SQLite.
- **Unified Contract Resolution (`ImportExecutionService.cs`)**: Extracted canonical `ResolveContractNumber` helper applied equally across pre-fetch bulk query, duplicate checking, and row processing.
- **Case-Insensitive Normalized In-Memory Map (`ImportExecutionService.cs`)**: Pre-fetched existing contracts dictionary (`existingMap`) uses `NormalizeNumber` keys and `StringComparer.OrdinalIgnoreCase` to prevent false misses during upsert checks.
- **In-Batch Duplicate De-duplication (`ImportExecutionService.cs`)**: Multiple rows referencing the same contract number in the same batch or across chunks are merged and updated in memory rather than causing duplicate batch insert attempts.
- **Pre-Insert Database Existence Guard (`ImportExecutionService.cs`)**: Re-checks SQLite database before calling `CreateBatchAsync` to filter out any contracts committed concurrently or in prior chunks.
- **Soft-Deleted Contract Full Restoration (`ImportExecutionService.cs`)**: When importing a contract that was soft-deleted (`IsActive == false`), reactivates the contract (`IsActive = true`) and updates all fields (`TotalAmount`, `SaleStartDate`, `CustomerName`, `GroupId`, `PvId`, `Quota`, `Version`, `MatriculaId`, `TempMatricula`, `Metadata`, etc.) with incoming data, identical to an insert update.
- **ChangeTracker Cleanup on Failure (`ImportsController.cs`)**: Clears EF Core `ChangeTracker` before executing the session status update in `ConfirmImportInternal` exception handler to avoid re-triggering constraint violations.

### Key Files Modified
- `SalesApp.Api/Repositories/ContractRepository.cs` — Normalized `ContractNumber` in `CreateAsync` and `CreateBatchAsync`.
- `SalesApp.Api/Services/ImportExecutionService.cs` — Added `ResolveContractNumber`, updated `existingMap` dictionary keys with case-insensitivity, added duplicate guards, and implemented full field updates for restored soft-deleted contracts.
- `SalesApp.Api/Controllers/ImportsController.cs` — Added `_context.ChangeTracker.Clear()` before updating session status on failure.
- `client/e2e-test/e2e/import_dashboard_upsert_robustness.spec.ts` — Comprehensive E2E test covering re-import updates, leading-zero normalization duplicates, and compound cota upserts.
- `client/e2e-test/playwright.config.ts` — Registered new E2E test under `tear-2b-roles`.

## Relatórios - Contagem de Usuários Ativos vs Inativos (2026-09-01)

Adiciona a opção configurável `"Contar usuários ativos vs inativos"` na seção de **Colunas de Saída** na criação e edição de relatórios, permitindo calcular e exibir a contagem agregada de usuários únicos ativos e inativos no resumo do relatório.

### Key Capabilities
- **Switch Independente de Contagem (`CountActiveUsers`)**: Permite habilitar a sumarização de usuários ativos vs inativos de forma independente ou em conjunto com a soma monetária de contratos e retenção (`SumTotal`).
- **Avaliação Canônica de Usuário Ativo**: Aplica a mesma regra de negócio da coluna `"Usuário Ativo"` (`ResolveUserActive`):
  - **Ativo**: `user.IsActive == true` **E** usuário criado há pelo menos 15 dias (`CreatedAt <= now - 15d`) **E** último acesso nos últimos 30 dias (`LastAccessedAt >= now - 30d`).
  - **Inativo**: Todos os outros usuários únicos associados aos contratos filtrados.
  - Contratos sem usuário vinculado (`c.User == null`) são desconsiderados da contagem de usuários.
- **Deduplicação de Usuários**: Agrupa e deduplica usuários por identificador único para garantir que múltiplos contratos do mesmo vendedor/usuário não inflem a contagem.
- **Exibição Dinâmica no Sumário**:
  - Se ambas as opções estiverem desligadas (`!sumTotal && !countActiveUsers`), o card de resumo do relatório permanece oculto.
  - Se apenas `Contar usuários ativos vs inativos` estiver ativo, exibe os badges de métrica `"Usuários Ativos"` e `"Usuários Inativos"` juntamente com a contagem geral.
  - Se ambas as opções estiverem ativas, exibe tanto o montante financeiro/retenção quanto os contadores de usuários ativos e inativos.
- **Suporte Completo no Frontend e Backend**: Suportado no Live Preview (`ReportFormPage.tsx`), na visualização de resultados de relatórios (`ReportResultsPage.tsx`) e na visualização de widgets/execução salva (`ViewExecutionPage.tsx`).

### Key Files Modified
- `SalesApp.Api/ReportFilters/Models/ReportFilter.cs` — Adicionada propriedade `CountActiveUsers`.
- `SalesApp.Api/ReportFilters/DTOs/CreateReportFilterRequest.cs` & `UpdateReportFilterRequest.cs` — Suporte no payload de criação e edição.
- `SalesApp.Api/ReportFilters/DTOs/ReportFilterResponse.cs` & `ReportResultsResponse.cs` — Retorno das propriedades `CountActiveUsers`, `ActiveUsersCount` e `InactiveUsersCount`.
- `SalesApp.Api/ReportFilters/Repositories/DynamoDbReportFilterRepository.cs` — Mapeamento e persistência do atributo `countActiveUsers` no DynamoDB.
- `SalesApp.Api/ReportFilters/Services/ReportFilterService.cs` — Cálculo in-memory de usuários únicos ativos vs inativos durante a execução do relatório.
- `SalesApp.Tests/Services/ReportFilterServiceTests.cs` — Suíte de testes unitários validando a contagem de usuários ativos/inativos, deduplicação e independência de flags.
- `client/sales-dash/src/services/reportFilterService.ts` — Tipagem TypeScript atualizada.
- `client/sales-dash/src/components/Reports/ReportFormPage.tsx` — Switch de configuração e Live Preview com badges de contagem de usuários.
- `client/sales-dash/src/components/Reports/ReportResultsPage.tsx` — Renderização do sumário de usuários ativos e inativos na visualização de resultados.
- `client/sales-dash/src/components/Reports/ViewExecutionPage.tsx` — Renderização do sumário no card de execução/widget.

---

## 40. Perguntas e Respostas Pontuais (Survey / Q&A)

### Overview
Permite que superadministradores criem e distribuam perguntas rápidas (Sim/Não, escolha única ou múltipla escolha) para públicos segmentados com base em filtros de papel/role, email, nome e equipe. Os usuários recebem lembretes pontuais via modal na aplicação até 3 vezes ao dia até responderem (apenas respostas definitivas contam como respondidas) ou até o término do TTL de 2 dias. Superadministradores contam com dashboard com visão agregada e detalhada das respostas individuais, além da funcionalidade de reenvio com reinício de prazo.

### Key Capabilities
- **Criação e Distribuição Segmentada (Superadmin)**:
  - Criação de perguntas com título, enunciado e seleção de tipo:
    - *Sim / Não*: Pergunta binária com opções diretas "Sim" e "Não".
    - *Escolha Única*: Seleção exclusiva a partir de opções dinâmicas configuráveis.
    - *Múltipla Escolha*: Seleção combinada de uma ou mais opções.
  - Painel de seleção de destinatários com filtros instantâneos por papel (`role`), email, nome e equipe (`Team`).
  - Ações em lote: selecionar todos os filtrados e limpar seleção, com contador de selecionados em tempo real.
- **Ciclo de Vida da Pergunta e TTL de 2 Dias**:
  - Cada atribuição possui data de expiração calculada para `SentAt + 2 dias`.
  - Perguntas expiradas deixam de ser exibidas no fluxo de respostas ativas automaticamente.
- **Apresentação e Rate-Limiting no Cliente (3x ao dia)**:
  - Armazenamento local no cliente para verificação periódica (3 vezes ao dia, a cada 8 horas).
  - Modal automático não invasivo exibido no máximo 3 vezes por dia por pergunta.
  - Fechar o modal (botão "X") ou clicar em "Responder depois" mantém a pergunta como **não respondida** (o questionamento reaparecerá no próximo intervalo até o término do prazo).
- **Indicador no Menu e Painel de Histórico ("Meu QA")**:
  - Badge numérico vermelho no item `"QA"` do menu indicando a quantidade de perguntas pendentes.
  - Página dedicada de histórico (`#/qa`) disponível para todos os usuários com abas: Todas, Pendentes, Respondidas e Expiradas.
  - Botão de "Responder agora" diretamente pelo histórico.
- **Relatório de Resultados, Filtragem e Reenvio**:
  - Superadministradores visualizam estatísticas agregadas (gráfico de progresso percentual e total de votos por opção).
  - Tabela detalhada de respostas individuais por usuário com data e hora.
  - **Ordenação Cronológica Decrescente**: as respostas individuais são exibidas da mais recente para a mais velha (respondidos mais recentes por `AnsweredAt` desc no topo, seguidos de não respondidos por `SentAt` desc, com desempate por nome alfabético), refletindo na visão geral e nos filtros.
  - **Filtro de Respostas por Abas**: Abas dinâmicas baseadas no tipo e opções da pergunta ("Todas", "Sim", "Não", "Não respondidas" ou opções customizadas), exibindo contadores em tempo real para isolar usuários por resposta.
  - **Busca por Nome e Email**: Campo de texto com busca instantânea combinável com o filtro de abas.
  - Ação de **Reenviar para não respondidos**: redefine o status para pendente, reseta o TTL para mais 2 dias e reativa os avisos no cliente.

### Key Files Created/Modified
- `SalesApp.Api/Models/Survey.cs`, `SurveyAssignment.cs`, `SurveyResponse.cs` — Modelos de domínio.
- `SalesApp.Api/Data/AppDbContext.cs` — DbSets e configuração do Fluent API com índices relacionais.
- `SalesApp.Api/Migrations/20260904120000_AddSurveyTables.cs` — Migração do banco de dados SQLite.
- `SalesApp.Api/DTOs/SurveyDtos.cs` — DTOs de criação, resultados, respostas e histórico.
- `SalesApp.Api/Repositories/ISurveyRepository.cs` & `SurveyRepository.cs` — Repositório com suporte a expiração em lote e limpeza de respostas para reenvio.
- `SalesApp.Api/Services/ISurveyService.cs` & `SurveyService.cs` — Regras de negócio, validação, serialização de opções e agregação estatística.
- `SalesApp.Api/Controllers/SurveysController.cs` — Endpoints protegidos por autorização superadmin e endpoints para usuários comuns.
- `client/sales-dash/src/types/Survey.ts` — Interfaces TypeScript.
- `client/sales-dash/src/services/apiService.ts` — Métodos da API para pesquisas e respostas.
- `client/sales-dash/src/services/surveyPollingService.ts` — Serviço de polling 3x/dia, rate-limiting local e eventos de ciclo de vida.
- `client/sales-dash/src/components/Survey/SurveyModal.tsx` & `.css` — Modal interativo de resposta com suporte a todos os tipos de pergunta.
- `client/sales-dash/src/components/Survey/SurveyResultModal.tsx` — Modal de análise de respostas e reenvio para superadmin.
- `client/sales-dash/src/components/Survey/SurveyPage.tsx` & `.css` — Página de administração de perguntas com filtros e seleção em massa.
- `client/sales-dash/src/components/Survey/MyQAPage.tsx` & `.css` — Página de histórico de perguntas do usuário.
- `client/sales-dash/src/components/Menu.tsx` — Item de menu "Perguntas" (superadmin) e "QA" com badge numérico.
- `client/sales-dash/src/App.tsx` — Rotas `#/surveys`, `#/qa`, inicialização do polling e montagem do modal global.

---

## 41. Coluna e Filtro Aguardando Pagamento e Campo Tem Pagamento? no Import

### Overview
Adiciona o suporte ao campo `Tem Pagamento?` a partir da importação de arquivos do Power BI (`contractDashboard`), armazenando-o no banco de dados como propriedade do contrato. Adiciona também a coluna e filtro "Aguardando Pagamento" na listagem de contratos, permitindo identificar contratos com status "Normal" (ativo) que ainda não possuem pagamento registrado.

### Key Capabilities
- **Importação do Campo `Tem Pagamento?`**:
  - Exclusivo para o template `contractDashboard` de importação de contratos.
  - Reconhece colunas com variações de cabeçalho (`Tem Pagamento?`, `Tem Pagamento`, `TemPagamento`).
  - Mapeamento determinístico dos valores: `"Sim"` -> `true`, `"Não"` -> `false`.
  - Persistência na coluna `HasPayment` (`INTEGER`/`boolean?`) da tabela `Contracts`.
- **Cálculo da Coluna "Aguardando Pagamento"**:
  - Valor binário (`Sim` / `Não`).
  - **Sim**: contrato com status canônico `"Active"` ("Normal") E `HasPayment == false` ("Não").
  - **Não**: todos os outros cenários (contratos com `HasPayment == true`, `null` ou status diferente de "Normal").
- **Exibição e Controle de Visibilidade**:
  - Disponível na tabela de contratos (`ContractsPage`).
  - Escondida por padrão nas preferências de colunas (`visibleColumns.awaitingPayment = false`).
  - Habilitável a qualquer momento através do modal de seleção de colunas ("Colunas").
- **Filtro no Backend e Frontend**:
  - Filtro dedicado na barra de ferramentas: Todos / Sim / Não.
  - Integração nos endpoints da API de listagem de contratos (`awaitingPayment` booleano opcional) com paginação e ordenação preservadas.
  - Integração no serviço de exportação em Excel (`ExportService`).

### Key Files Created/Modified
- `SalesApp.Api/Models/Contract.cs` — Adição da propriedade `HasPayment` (`bool?`).
- `SalesApp.Api/Migrations/20260904190000_AddHasPaymentToContracts.cs` & `AppDbContextModelSnapshot.cs` — Migração para adição da coluna `HasPayment` no SQLite.
- `SalesApp.Api/DTOs/ContractResponse.cs` — Adição de `HasPayment` e `IsAwaitingPayment`.
- `SalesApp.Api/Controllers/ContractsController.cs` — Mapeamento de `IsAwaitingPayment` e parâmetro de consulta `awaitingPayment`.
- `SalesApp.Api/Repositories/IContractRepository.cs` & `ContractRepository.cs` — Suporte a filtro por `awaitingPayment` no Entity Framework Core.
- `SalesApp.Api/Data/DbSeeder.cs` & `Controllers/ImportsController.cs` — Configuração de mapeamentos padrão do template `contractDashboard`.
- `SalesApp.Api/Services/ImportExecutionService.cs` — Leitura, conversão e persistência do campo `HasPayment` durante importação.
- `SalesApp.Api/DTOs/ContractExportRequest.cs` & `Services/ExportService.cs` — Suporte ao filtro na exportação para planilha.
- `client/sales-dash/src/services/contractService.ts` & `apiService.ts` — Tipagens e parâmetros de requisição.
- `client/sales-dash/src/components/ContractsPage.tsx` — Coluna com visibilidade toggleable (default oculta), filtro e persistência.
- `SalesApp.Tests/ContractRepositoryTests.cs` & `ContractsControllerTests.cs` — Testes unitários para mapeamento, regra de cálculo e filtragem.

---

## 42. Filtro Aguardando Pagamento no Módulo de Relatórios (Reports)

### Overview
Adiciona o filtro "Aguardando Pagamento" nas configurações de relatórios (`ReportFilter`), permitindo filtrar contratos que estão com status "Normal" (ativo) e ainda sem pagamento (`HasPayment == false`), além de excluir tais contratos do cálculo de taxas de retenção quando o filtro estiver ativo.

### Key Capabilities
- **Configuração de Filtro em Relatórios**:
  - Novo campo `AwaitingPayment` (`bool?`) no modelo `FilterConfig`, DTOs de criação/atualização e resposta.
  - Salvo na persistência do DynamoDB junto com os demais filtros do relatório.
- **Lógica de Filtragem e Retenção em Memória**:
  - Aplicado em memória no `ReportFilterService.ExecuteAsync`:
    - Quando `true`: inclui apenas contratos com `ContractStatus == "Active"` e `HasPayment == false`.
    - Quando `false`: exclui contratos nessa condição.
    - Quando `null`: não aplica filtro.
  - Executado **antes** do cálculo das métricas de retenção por email, equipe, classificação e resumo geral, garantindo que contratos excluídos não afetem o denominador ou numerador das taxas de retenção quando o filtro estiver ativo.
- **Interface do Usuário (`ReportFormPage`)**:
  - Campo seletor "Aguardando Pagamento" com opções: "Todos" (default), "Sim (Aguardando pagamento)" e "Não".
  - Totalmente integrado na criação, edição e visualização de relatórios.

### Key Files Created/Modified
- `SalesApp.Api/ReportFilters/Models/FilterConfig.cs` — Adição de `AwaitingPayment` (`bool?`).
- `SalesApp.Api/ReportFilters/DTOs/CreateReportFilterRequest.cs` & `ReportFilterResponse.cs` — Suporte a `AwaitingPayment` em requests/responses de relatórios.
- `SalesApp.Api/ReportFilters/Services/ReportFilterService.cs` — Mapeamento, serialização e filtragem em memória antes do cálculo de retenção.
- `client/sales-dash/src/services/reportFilterService.ts` — Tipagem TypeScript com `awaitingPayment?: boolean`.

---

## 43. Reconciliação de Contratos — Comparação por Usuário e Extração Inteligente de Planilhas

### Overview
Adiciona a aba **"Comparação por Usuário"** na tela de Reconciliação de Contratos (`/#/contract-reconciliation`), permitindo cruzar o total financeiro e contagem de contratos de cada consultor/vendedor entre a planilha externa enviada (XLSX/CSV) e o sistema interno, com suporte a múltiplos formatos monetários e identificação prioritária de colunas.

### Key Capabilities
- **Tabela Comparativa de 4 Colunas**:
  - `Nome do Usuário`: Nome oficial do consultor/vendedor no sistema ou na planilha.
  - `Total Planilha`: Soma financeira dos contratos atribuídos ao usuário na planilha.
  - `Total Sistema`: Soma financeira dos contratos atribuídos ao usuário no sistema para o período/equipe selecionado.
  - `Qtd Contratos`: Diferença de quantidade de contratos (`XLSX - Sistema`), exibida com badges coloridos (`+N` verde, `-N` vermelho, `0` cinza).
- **Extração Inteligente de Colunas e Precedência Exata**:
  - **Coluna de Valor**: Prioridade máxima para colunas exatamente nomeadas `Valor` (case-insensitive), com exclusão automática de colunas secundárias como `Valor da Parcela`, `Taxa`, `Entrada`.
  - **Coluna de Consultor/Vendedor**: Detecção prioritária em duas fases:
    1. Fase 1: Busca colunas específicas de vendedor (`Consultor`, `Consultora`, `Vendedor`, `Vendedora`, `Comissionado`, `Comissionada`, `Assessor`, `Corretor`) com precedência de correspondência exata.
    2. Fase 2: Busca por identificadores alternativos (`Matrícula`, `Email`, etc.), excluindo expressamente colunas de terceiros como `Nome PV` e `Nome do Cliente`.
- **Parser Monetário com Suporte a Múltiplos Separadores**:
  - Detecção dinâmica de formato monetário em strings mistas (`R$ 140,000.00`, `R$ 140.000,00`, `140000.00`, `140000,00`).
  - Se a string contiver ambos os separadores `,` e `.`, identifica qual é o milhar e qual é o decimal com base na posição do último separador, evitando truncamento para valores decimais baixos.
- **Exportação Nativa XLSX com Nomenclatura Descritiva por Problema**:
  - Exportação de arquivos `.xlsx` nativos gerados via `EPPlus` no backend com cabeçalhos estilizados, larguras automáticas e formatação numérica adequada.
  - Nome do arquivo dinâmico e autoexplicativo baseado no problema da aba e no escopo selecionado (`{EQUIPE}`, `{USUARIO}` ou `Geral`):
    1. *No XLSX (Não cadastrados no Sistema)*: `Contratos na planilha que não existem no sistema - {ESCOPO}.xlsx`
    2. *No Sistema (Ausentes no XLSX)*: `Contratos no sistema que não existem na planilha ou consultor diferente - {ESCOPO}.xlsx`
    3. *Divergência de Valor*: `Divergência de valor entre planilha e sistema - {ESCOPO}.xlsx`
    4. *Divergência de Data*: `Divergência de data da venda entre planilha e sistema - {ESCOPO}.xlsx`
    5. *Divergência de Consultor*: `Divergência de consultor entre planilha e sistema - {ESCOPO}.xlsx`
    6. *Divergência de Status*: `Divergência de status entre planilha e sistema - {ESCOPO}.xlsx`
    7. *Sem Usuário Atribuído*: `Contratos na planilha sem consultor identificado no sistema - {ESCOPO}.xlsx`
    8. *Comparação por Consultor*: `Comparação financeira e contratos por consultor - {ESCOPO}.xlsx`
  - Sanitização automática de caracteres especiais inválidos para nomes de arquivos.
- **Classificação Precisa de Contratos por Divergência e Atribuição de Usuário**:
  - **Importados sem Usuário (`unassignedUserContracts`)**: Contratos presentes no XLSX com consultor informado cujo contrato correspondente no sistema possui `UserInternalId == null`. Contratos sem identificação de vendedor na planilha não são classificados como sem usuário.
  - **Divergência de Vendedor (`sellerMismatches`)**: Contratos existentes em ambas as fontes onde o usuário no sistema difere do vendedor da planilha, exibindo lado a lado o vendedor no sistema e no XLSX.
  - **No XLSX / Não Cadastrados (`missingInSystem`)**: Contratos presentes na planilha que não existem na base de dados do sistema.
  - Agregação financeira fidedigna no `Total Planilha` da tabela de comparação de usuários sem descartes prematuros.
- **Detecção Inteligente de Padrão de Data (`Data da Venda`)**:
  - Resolução determinística e global do padrão do arquivo (`dd/MM/yyyy` vs `MM/dd/yyyy`) seguindo 4 níveis de precedência:
    1. **Valores Impossíveis (> 12)**: Identificação por dia/mês inválido na coluna (ex: `28/04/2025` define `dd/MM/yyyy`; `04/28/2025` define `MM/dd/yyyy`).
    2. **Cruzamento com o Sistema**: Desempate de datas ambíguas confrontando diretamente com a data real dos mesmos contratos no banco de dados.
    3. **Metadados do Excel**: Leitura da máscara numérica de data da célula via `EPPlus` (`worksheet.Cells[r, c].Style.Numberformat.Format`).
    4. **Fallback Brasil**: `dd/MM/yyyy` como padrão em caso de empate total.
  - O padrão é descoberto uma única vez para a planilha e aplicado uniformemente em todas as linhas.
- **Preenchimento Automático do Período de Venda**:
  - Endpoint `POST /api/contractreconciliation/detect-date-range`: ao carregar o arquivo na interface, analisa as datas da planilha e preenche automaticamente os inputs `Data Inicial (Venda)` e `Data Final (Venda)` com a data mais antiga e mais recente encontradas.
- **Resolução Inteligente de Consultores e Normalização de Matrícula**:
  - Leitura dedicada da coluna `Matrícula` da planilha através de aliases (`matricula`, `matrícula`, `matriculanumber`, `codigoconsultor`, etc.).
  - Indexação dupla de usuários por matrícula no sistema (número original e número normalizado via `NormalizationUtils.NormalizeNumber`, removendo zeros à esquerda, ex: `003650` -> `3650`).
  - Resolução combinada de vendedor na reconciliação: busca por email/nome/matrícula do consultor, pela coluna de matrícula normalizada da linha e, caso o contrato já exista no sistema com vendedor atribuído, associa o consultor do sistema quando os nomes forem compatíveis.
  - Na aba **"Comparação por Usuário"**, consolida a produção financeira e contagem de contratos (`Total Planilha` e `Total Sistema`) sob a mesma chave do consultor, eliminando a ocorrência de produção zerada no sistema para consultores existentes.
- **Escopo Global de Usuários para SuperAdmin no Filtro de Contratos**:
  - `UsersController.cs` e `ContractsPage.tsx` identificam SuperAdmin de forma robusta (`role_id == "1"`, role `SuperAdmin` ou permissão `system:superadmin`), liberando a visualização de todos os usuários no dropdown de filtros de Contratos sem restrição pela árvore hierárquica (`scopeToDescendants`), enquanto preserva a restrição por descendentes para usuários e papéis subordinados.
- **Card de KPI dedicado "Comparação por Usuário"** exibindo o total de usuários analisados.
- **Toggle opcional** para permitir correspondência parcial de nomes quando único.

### Key Files Created/Modified
- `SalesApp.Api/Services/ReconciliationDateDetector.cs` — Lógica pura e estática de detecção em 4 níveis de formato de data e extração de intervalo (`minDate`/`maxDate`).
- `SalesApp.Api/DTOs/ContractReconciliationDTOs.cs` — DTOs `DetectDateRangeResponseDto`, `UserComparisonItemDto`, `ExportReconciliationTabRequestDto`.
- `SalesApp.Api/Controllers/ContractReconciliationController.cs` — Endpoint `POST /api/contractreconciliation/detect-date-range`, extração de matrícula normalizada, resolução inteligente de vendedores e endpoint `POST /api/contractreconciliation/export-xlsx`.
- `SalesApp.Api/Controllers/UsersController.cs` — Validação de SuperAdmin ampla para ignorar restrição de descendentes.
- `client/sales-dash/src/services/apiService.ts` — Métodos `detectReconciliationDateRange`, `exportReconciliationXlsx` e tipos TypeScript.
- `client/sales-dash/src/components/ContractsPage.tsx` — Carregamento irrestrito de usuários no filtro para SuperAdmin.
- `client/sales-dash/src/components/ContractReconciliationPage.tsx` & `.css` — Auto-preenchimento de período no upload de arquivo, indicador de padrão de data detectado, aba "user-comparison", KPI card, tabela com badges e exportação XLSX nativa.

## [2026-09-10] — Separação de Cancelado vs Desistente e Regras de Retenção com Todos os Filtros

### Contexto & Motivação
- No formulário de relatórios (`ReportFormPage.tsx`), o status `Defaulted` estava incorretamente rotulado como `"Desistente/Excluído"`, misturando os conceitos de cancelamento e desistência.
- O usuário desejava não contar o estado "Desistente" nas métricas de retenção, enquanto o estado "Cancelado" (`Defaulted`) deve ser computado no denominador para refletir a taxa real de retenção da carteira.
- Contratos com status `Active` e `HasPayment == false` ("Aguardando Pagamento") não eram detectados como pendentes nas fórmulas de retenção devido à checagem restrita a `ContractStatus.AwaitingPayment`, inflando indevidamente as taxas de retenção.

### Mudanças Realizadas
1. **Separação de Estados**:
   - `Defaulted` agora é rotulado e tratado explicitamente como **Cancelado**.
   - `Desistente` é tratado como **Desistente**.
2. **Seleção Padrão de Status**:
   - Novos relatórios vêm por padrão com todos os status selecionados exceto `Desistente`:
     `['Active', 'Late1', 'Late2', 'Late3', 'Defaulted', 'Transferred', 'AwaitingPayment']`.
3. **Regras de Cálculo de Retenção**:
   - Contratos **Desistentes** nunca são computados na retenção (excluídos do numerador e do denominador).
   - Contratos **Cancelados** (`Defaulted`) entram no denominador da retenção (`totalAmount`), reduzindo a taxa de retenção como esperado para inadimplência/cancelamento.
   - Contratos em **Aguardando Pagamento** (`Active` com `HasPayment == false` ou status literal `AwaitingPayment`):
     - Quando o filtro for `Aguardando Pagamento = Não`: contratos são excluídos da lista e não refletem na retenção.
     - Quando o filtro for `Aguardando Pagamento = Sim`: contratos são listados e incluídos na retenção (`includeAwaitingPayment = true`).
     - Quando o filtro for `Todos`: contratos são listados na tabela, mas ignorados das fórmulas de retenção.
   - Todos os filtros configurados (Datas, Equipes, Lojas, Vendedores, Grupos, Matrículas, PVs, Classificações, Desempenho e Status) são aplicados de forma consistente.
4. **Unificação via `ReportRetentionCalculator`**:
   - As retenções por vendedor (`_retentionByEmail`), por equipe (`_retentionByTeam`), por classificação (`_retentionByClassification`) e geral (`overallRetention`) utilizam o mesmo motor estático puro, garantindo total coerência entre as colunas da tabela e o card de sumário.

### Arquivos Modificados
- `SalesApp.Api/ReportFilters/Services/ReportRetentionCalculator.cs` — Adição dos métodos puros `IsAwaitingPayment` e `IsDesistente`; atualização de `CalculateOverallRetention` para excluir `Desistente` e tratar `AwaitingPayment`.
- `SalesApp.Api/ReportFilters/Services/ReportFilterService.cs` — Unificação dos cálculos de retenção chamando `ReportRetentionCalculator.CalculateOverallRetention`; adição do helper `MatchesStatus` para suporte correto a `AwaitingPayment` e `Desistente`; aplicação de filtros de desempenho com as novas regras.
- `client/sales-dash/src/components/Reports/ReportFormPage.tsx` — Separação das opções `Cancelado` (`Defaulted`) e `Desistente` no multiselect; definição da constante `DEFAULT_REPORT_STATUSES` com todos os status exceto `Desistente`.
- `SalesApp.Tests/Services/ReportRetentionCalculatorTests.cs` — Testes unitários para `IsAwaitingPayment`, `IsDesistente`, exclusão de desistentes e impacto de cancelados/aguardando pagamento.
- `SalesApp.Tests/Services/ReportFilterServiceTests.cs` — Testes de integração unitária para `ExecuteAsync` cobrindo retenção com cancelados, exclusão de desistentes e variações do filtro `AwaitingPayment`.
## [2026-09-17] — Ordenação Cronológica Decrescente de Respostas de Pesquisas (QA)

### Contexto & Motivação
Ao abrir os detalhes de uma pesquisa em `Gerenciamento de Perguntas / QA > Perguntas Enviadas`, a listagem de respostas individuais estava ordenada alfabeticamente por nome de usuário. O usuário solicitou que as respostas apareçam sempre da mais recente para a mais velha, tanto na listagem geral quanto ao utilizar os filtros de abas e a busca por nome/email.

### Mudanças Realizadas
1. **Ordenação na API (`SurveyService.cs`)**:
   - `GetSurveyResultsAsync`: alterada a ordenação das respostas individuais para:
     - Respostas já respondidas (`status == 'answered'`) ordenadas por data de resposta (`AnsweredAt`) decrescente no topo.
     - Respostas não respondidas (`pending` e `expired`) ordenadas por data de envio (`SentAt`) decrescente.
     - Critério de desempate alfabético por nome do usuário (`UserName`).
2. **Propagação Automática no Frontend**:
   - Como o frontend (`SurveyResultModal.tsx`) realiza filtros preservando a ordem dos dados recebidos da API, as respostas filtradas por abas e por campo de busca herdam diretamente essa ordem cronológica decrescente.
3. **Testes Unitários**:
   - `SalesApp.Tests/Services/SurveyServiceTests.cs` validando o ordenamento esperado com múltiplos cenários (respondidos recentes, pendentes recentes, expirados e desempate por nome).

### Arquivos Modificados / Criados
- `SalesApp.Api/Services/SurveyService.cs` — Atualização da ordenação de respostas individuais em `GetSurveyResultsAsync`.
- `SalesApp.Tests/Services/SurveyServiceTests.cs` — Teste unitário para garantia da ordenação.

## [2026-09-21] — Seletor de Datas Relativas no Modal de Scrape e Disjuntor de Autenticação Anti-Bloqueio (AVA PRO)

### Contexto & Motivação
1. **Datas Relativas**: Facilitar a configuração do período retroativo padrão nas contas de extração (`ScrapeDashboard.tsx`), substituindo a digitação manual de mês por opções rápidas baseadas no mês atual (1, 3, 12 e 15 meses), além de mês específico e todas as datas (sem filtro).
2. **Disjuntor de Autenticação (Circuit Breaker)**: O AVA PRO bloqueia contas que realizam 3 tentativas com senha errada. Ao submeter lotes multi-mês (ex: 15 meses gerando 15 jobs sequenciais), uma alteração de senha no portal pelo usuário ou senha incorreta provocaria o bloqueio imediato da matrícula. O disjuntor interrompe o lote e cancela os jobs restantes logo na primeira falha de senha (`wrong-password`), protegendo a conta do consultor.

### Funcionalidades & Arquitetura
1. **Seletor de Período Relativo (`ScrapeDashboard.tsx`)**:
   - Opções configuráveis:
     - *Último 1 mês (Mês atual)*: `calculateRelativeMonth(1)`
     - *Últimos 3 meses*: `calculateRelativeMonth(3)`
     - *Últimos 12 meses (1 ano)*: `calculateRelativeMonth(12)`
     - *Últimos 15 meses (Máximo)*: `calculateRelativeMonth(15)`
     - *Mês Específico (Personalizado)*: exibe o campo `type="month"` para escolha livre.
     - *Todas as datas (Sem filtro)*: define `defaultStartMonth` como vazio/nulo.
   - Resumo dinâmico exibindo a data inicial e o escopo até o mês corrente.
2. **Disjuntor de Autenticação (Circuit Breaker) no Scraper (`tokenManager.js`, `server.js`, `worker.js`)**:
   - Ao capturar `AuthError('wrong-password')`:
     - Dispara `tokenManager.markAuthFailure(matricula, reason)` e `tokenManager.abortRun(runId, reason)`.
     - Invalida os tokens em cache (`invalidateTokens`).
   - Jobs subsequentes da fila em memória (`server.js`) ou da fila SQS (`worker.js`):
     - Ao iniciar, verificam `isAuthLocked(matricula)` ou `isRunAborted(runId)`.
     - Se ativo, abortam imediatamente sem abrir o navegador Puppeteer e sem submeter login ao AVA PRO, retornando falha explicativa e deletando a mensagem da fila para evitar loops venenosos.
   - Rearme do disjuntor via `/test-auth` ou `/reset-auth-lock` assim que novas credenciais forem enviadas para teste.
3. **Bloqueio Preventivo na API (`ScrapeController.cs` e `ScrapeOrchestrator.cs`)**:
   - Ao receber callback com `authStatus == 'wrong-password'`, o backend marca imediatamente `ScrapeConfig.CredentialStatus = "wrong-password"`.
   - `POST /api/scrape/jobs/{configId}` rejeita disparos para contas marcadas com `wrong-password` até que a senha seja atualizada e validada.
   - Frontend bloqueia o botão de disparo manual com aviso orientando o usuário a atualizar as credenciais.

### Arquivos Modificados
- `client/sales-dash/src/components/Scrape/ScrapeDashboard.tsx` — Adição do `<Select>` de datas relativas, helper `calculateRelativeMonth`, suporte a mês customizado e guarda de `credentialStatus` em `handleTrigger`.
- `pbi-scraper/tokenManager.js` — Implementação do estado e métodos de Circuit Breaker (`markAuthFailure`, `isAuthLocked`, `getAuthFailureReason`, `resetAuthLock`, `abortRun`, `isRunAborted`, `clearAllAuthLocks`).
- `pbi-scraper/server.js` — Verificação de circuit breaker no início de jobs da fila, acionamento do disjuntor no catch de `wrong-password`, reset em `/test-auth` e novo endpoint `/reset-auth-lock`.
- `pbi-scraper/worker.js` — Verificação de circuit breaker no consumidor SQS e marcação no catch de `wrong-password`.
- `SalesApp.Api/Controllers/ScrapeController.cs` — Validação impeditiva de disparo para contas com `CredentialStatus == "wrong-password"`.
- `SalesApp.Api/Services/ScrapeOrchestrator.cs` — Atualização do `CredentialStatus` para `"wrong-password"` no callback da API.

## [2026-09-23] — Priorização de Proprietários/Gestores ao Filtrar Matrículas na UI

### Contexto & Motivação
Na tela de Gerenciamento de Matrículas (`/#/matriculas`), ao pesquisar ou filtrar por número de matrícula / usuário, é essencial que o proprietário/gestor da matrícula (`isOwner === true`) apareça em primeiro lugar para facilitar a identificação imediata do responsável titular, seguido dos demais usuários e matrículas associadas.

### Funcionalidades & Arquitetura
1. **Ordenação Condicional de Filtro (`MatriculasPage.tsx`)**:
   - Quando o campo de pesquisa possuir tokens ativos, a lista filtrada é ordenada usando a função pura `sortFilteredMatriculas`:
     - **1º Critério**: Registros onde `isOwner === true` vêm antes dos demais (`isOwner === false`).
     - **2º Critério**: Ordenação alfanumérica pelo número da matrícula (`matriculaNumber`).
     - **3º Critério**: Ordenação alfabética pelo nome do usuário (`userName`).
   - Quando não houver busca ativa, a ordenação padrão original da listagem é preservada intacta.

### Arquivos Modificados
- `client/sales-dash/src/components/MatriculasPage.tsx` — Implementação da função `sortFilteredMatriculas` e aplicação no `useMemo` da listagem ao realizar busca.

## [2026-09-23] — Inclusão de Usuários Inativos no Filtro, Coluna Equipe em Contratos e Reativação de Equipes

### Contexto & Motivação
Aprimoramento da gestão operacional e relatórios:
1. **Filtro de Usuários em Contratos**: Gestores precisam auditar ou filtrar contratos pertencentes a vendedores desligados/inativos sem poluir a lista padrão de seleção.
2. **Identificação da Equipe do Contrato**: Cada contrato agora evidencia a qual equipe o vendedor pertencia no exato momento da venda (`SaleStartDate`), mantendo consistência histórica de transferências de equipe.
3. **Reativação e Ciclo de Vida de Equipes**: Superadministradores podem filtrar equipes por status (ativas, inativas, todas) e reativar equipes que foram desativadas via soft delete, preservando o histórico de associações de membros.

### Funcionalidades & Arquitetura
1. **Preferência "Incluir usuários desativados no filtro Usuário" (`/#/contracts`)**:
   - Preferência persistida no servidor por usuário (`User.IncludeInactiveUsersInFilter`), acessível nas configurações da página de contratos.
   - Ao ativar, a lista do filtro de usuários traz ativos e desativados (`status=all`).
   - Usuários inativos recebem destaque visual no dropdown com sufixo `(Inativo)` e badge vermelha.
2. **Coluna "Equipe" na Tabela de Contratos (`/#/contracts`)**:
   - DTO `ContractResponse` enriquecido com o campo `TeamName`.
   - Backend calcula o time histórico através de `UserTeams` ativo no intervalo de `contract.SaleStartDate`.
   - Nova coluna `Equipe` exibida na tabela (visível por padrão) e gerenciável no modal de configuração de colunas.
3. **Filtro de Status e Reativação de Equipes (`/#/teams`)**:
   - Campo `IsActive` adicionado ao modelo `Team` e persistido via migration EF Core.
   - Endpoint `DELETE /teams/{id}` adaptado para soft delete (`team.IsActive = false`), mantendo o histórico de vínculos de vendedores.
   - Endpoint `PUT /teams/{id}/reactivate` exclusivo para superadministradores (`roleId == 1`), reativando a equipe.
   - Seletor de status (`Ativas`, `Inativas`, `Todas`) na tela de equipes com badge visual e botão de reativação para superadmin.

### Arquivos Modificados
- `SalesApp.Api/Models/User.cs` — Adição de `IncludeInactiveUsersInFilter`.
- `SalesApp.Api/Models/Team.cs` — Adição de `IsActive`.
- `SalesApp.Api/DTOs/ContractResponse.cs` — Adição de `TeamName`.
- `SalesApp.Api/DTOs/UserPreferencesDTOs.cs` — Suporte a `IncludeInactiveUsersInFilter`.
- `SalesApp.Api/DTOs/TeamDTOs.cs` — Adição de `IsActive` ao `TeamResponse`.
- `SalesApp.Api/Migrations/20260923170000_AddInactiveUserFilterAndTeamIsActive.cs` — Migration das novas colunas.
- `SalesApp.Api/Repositories/ITeamRepository.cs` e `TeamRepository.cs` — Suporte a status em `GetAllAsync`, soft delete em `DeleteAsync` e novo método `ReactivateAsync`.
- `SalesApp.Api/Repositories/ContractRepository.cs` — `Include` de `UserTeams.Team` nas consultas de contratos.
- `SalesApp.Api/Controllers/ContractsController.cs` — Mapeamento histórico de `TeamName` por data de início de contrato.
- `SalesApp.Api/Controllers/UsersController.cs` — Persistência da preferência `IncludeInactiveUsersInFilter`.
- `SalesApp.Api/Controllers/TeamsController.cs` — Filtro de status em `GetTeams` e novo endpoint `PUT /teams/{id}/reactivate`.
- `client/sales-dash/src/services/contractService.ts` — Propriedade `teamName` em `Contract` e parâmetro `includeInactive` em `getUsers`.
- `client/sales-dash/src/services/apiService.ts` — Tipos atualizados, `status` em `getTeams` e novo método `reactivateTeam`.
- `client/sales-dash/src/contexts/ReferenceDataContext.tsx` — Suporte a `status` em `fetchTeams`.
- `client/sales-dash/src/components/ContractsPage.tsx` — Coluna Equipe, configuração de visibilidade, switch de preferência no servidor e estilização de usuários inativos no filtro.
- `client/sales-dash/src/components/TeamsPage.tsx` — Filtro de status (ativas, inativas, todas), badge inativa e botão de reativar para superadmin.

## [2026-09-25] — Preservação de Mês e Metadados de Execução Individual no Detalhe do Scrape (SQS/DynamoDB)

### Contexto & Motivação
Na tela de Detalhes da Execução de Scrape (`ScrapeRunDetailPage.tsx`), a coluna "Mês (MM/YYYY)" apresentava incorretamente a etiqueta `"MÊS ATUAL"` para todos os processos individuais de um lote de múltiplos meses (ex.: 3 meses retroativos). Além disso, métricas como duração, autenticação e status do PowerBI apareciam zeradas/indefinidas (`0s`, `-`, `NÃO DETECTADO`).

A causa raiz era a perda do campo `scrapeDate` e métricas complementares durante o ciclo assíncrono SQS/DynamoDB: o serviço consumidor de resultados (`SqsResultBackgroundConsumerService`) não repassava o `scrapeDate` e métricas ao atualizar o status para `Succeeded` no DynamoDB. Além disso, a desduplicação (`DeduplicateJobs`) no serviço de log do DynamoDB não mesclava os atributos pré-existentes registrados na inicialização do job (`Pending`/`Running`).

### Funcionalidades & Arquitetura
1. **Consumidor de Resultados SQS (`SqsResultBackgroundConsumerService.cs`)**:
   - Extrai `scrapeDate`, `durationFormatted`, `durationSeconds`, `authStatus`, `powerBiLoaded`, `authSteps` e `completedAt` do corpo da mensagem SQS.
   - Persiste esses metadados no `additionalData` repassado a `logService.WriteJobStatusAsync` tanto para execuções bem-sucedidas (`Succeeded`) quanto em caso de erro na importação (`Failed`).
2. **Mesclagem Resiliente de Atributos no DynamoDB (`ScrapeDynamoLogService.cs`)**:
   - No método `DeduplicateJobs`, caso o registro de conclusão não contenha explicitamente campos como `ScrapeDate`, `Store`, `Matricula`, `UserEmail`, `AuthStatus`, `PowerBiLoaded` ou `Duration`, esses dados são recuperados a partir dos registros anteriores do ciclo de vida do mesmo `JobId` (`Pending` / `Running`).
   - Garante que mesmo registros históricos já existentes no DynamoDB passem a recuperar o `ScrapeDate` correto na visualização do detalhe da execução.
3. **Formatação Aprimorada de Meses no Frontend (`ScrapeRunDetailPage.tsx`)**:
   - Função pura `formatMonthYear` atualizada:
     - Retorna `"Todas as datas"` para scrapes sem filtro de data (`null`, vazio ou `'Padrão'`).
     - Converte formato `YYYY-MM` para `MM/YYYY` (ex.: `"2026-07"` -> `"07/2026"`).
     - Suporta múltiplos meses separados por vírgula (ex.: `"2026-07,2026-08"` -> `"07/2026, 08/2026"`).
4. **Worker SQS (`pbi-scraper/worker.js`)**:
   - Inclusão dos campos `durationSeconds`, `durationFormatted`, `authStatus`, `authMessage`, `powerbiLoaded`, `authSteps` e `retryCount` no payload SQS `resultsPayload`.

### Arquivos Modificados
- `SalesApp.Api/Services/SqsResultBackgroundConsumerService.cs` — Extração e persistência de `scrapeDate` e metadados no consumo SQS.
- `SalesApp.Api/Services/ScrapeDynamoLogService.cs` — Mesclagem resiliente de atributos entre itens do mesmo `JobId` em `DeduplicateJobs`.
- `client/sales-dash/src/components/Scrape/ScrapeRunDetailPage.tsx` — Formatação de data em `formatMonthYear` com suporte a "Todas as datas", formatação `MM/YYYY` e múltiplos meses.
- `pbi-scraper/worker.js` — Enriquecimento do `resultsPayload` com métricas completas de execução.

## [2026-09-25] — Retenção Automática de 30 Dias via TTL no DynamoDB (`pbi_scrape_logs`)

### Contexto & Motivação
Para evitar crescimento contínuo de registros históricos de scrape e logs de erros de sistema no DynamoDB sem gerar custos com capacidade de escrita ou exigir scripts de limpeza na VPS, foi implementado o recurso nativo **Time to Live (TTL)** da AWS na tabela `pbi_scrape_logs`.

### Funcionalidades & Arquitetura
1. **Atributo `TTL` com Timestamp Epoch em Segundos**:
   - `ScrapeDynamoLogService.WriteJobStatusAsync`: adiciona o campo numérico `TTL` (`N`) calculado como `DateTimeOffset.UtcNow.AddDays(_logRetentionDays).ToUnixTimeSeconds()`.
   - `ImportErrorService.LogErrorAsync`: também inclui o campo numérico `TTL` para permitir a expiração automática de erros de importação antigos.
2. **Configurabilidade (`appsettings.json`)**:
   - Parâmetro `PbiScraper:LogRetentionDays` configurado com valor padrão `30`.
   - Permite alterar o período de retenção (ex.: 30, 60, 90 dias) ou desativar (`0`) via configuração sem recompilar o código.
3. **Custo Zero e Exclusão Assíncrona**:
   - As exclusões efetuadas pelo mecanismo nativo de TTL do DynamoDB não consomem Write Capacity Units (WCU) e são executadas em segundo plano pela infraestrutura da AWS.

### Arquivos Modificados
- `SalesApp.Api/Services/ScrapeDynamoLogService.cs` — Inclusão do cálculo e gravação do atributo `TTL` no `PutItemAsync`.
- `SalesApp.Api/Services/ImportErrorService.cs` — Inclusão do cálculo e gravação do atributo `TTL` para logs de erro.
- `SalesApp.Api/appsettings.json` — Adição da chave `LogRetentionDays: 30` sob `PbiScraper`.

## [2026-10-30] — Ordenação Descendente e Paginação no Backend em Meus Contratos (`#/my-contracts`)

### Contexto & Motivação
Na tela **Meus Contratos** (`#/my-contracts`), os contratos eram listados sem paginação e ordenados originalmente por data de importação (`CreatedAt`). Para melhorar o fluxo de trabalho e o desempenho na visualização de grandes volumes de contratos, a listagem agora é apresentada em ordem cronológica decrescente pela **Data Início da Venda** (`SaleStartDate` / `contractStartDate`) e conta com paginação executada no backend de 100 em 100 contratos com controles idênticos à tela geral de contratos (`#/contracts`).

### Funcionalidades & Arquitetura
1. **Ordenação Descendente por Data de Venda**:
   - `ContractRepository.cs`: a consulta de contratos do usuário passa a ordenar de forma determinística por `c.SaleStartDate` decrescente, utilizando `c.Id` decrescente como critério de desempate.
2. **Paginação Eficiente no Backend (`GET /api/contracts/user/{userId}`)**:
   - Parâmetros opcionais `page` e `pageSize` adicionados à rota.
   - Quando informados, o repositório executa a contagem total (`totalCount`) e paginação via `Skip((page - 1) * pageSize).Take(pageSize)`.
   - O cálculo do resumo agregado (`AggregationSummary`) continua sendo executado sobre a totalidade dos contratos filtrados do usuário, garantindo precisão nos totais de vendas e taxas de retenção.
   - Quando `page` e `pageSize` são omitidos, a rota mantém o retorno completo retrocompatível (`ApiResponse<List<ContractResponse>>`).
3. **Paginador Padrão do Sistema na Interface (`MyContractsPage.tsx`)**:
   - Inclusão do componente padrão `<Pagination />` no topo (sem controles inferiores) e no rodapé (sem controles superiores) da tabela de contratos, exatamente igual ao layout de `#/contracts`.
   - Tamanho de página padrão inicializado em **100**, com seletor `[50, 100, 500]` e persistência da preferência em `localStorage['myContracts_pageSize']`.
   - Reset automático para a página 1 ao alterar qualquer filtro (datas, matrículas ou equipes).
   - A tabela de contratos solicitados/pendentes permanece sem alterações.

### Arquivos Modificados
- `SalesApp.Api/Repositories/IContractRepository.cs` — Adição das assinaturas `GetPagedByUserIdAsync` e `GetUserContractsAggregationAsync`.
- `SalesApp.Api/Repositories/ContractRepository.cs` — Extração de `BuildUserContractsQuery`, implementação de paginação e ordenação por `SaleStartDate` decrescente, e unificação de cálculo de agregação.
- `SalesApp.Api/Controllers/ContractsController.cs` — Suporte a `page` e `pageSize` em `GetUserContracts`, retornando `ApiResponse<PagedContractResponse>`.
- `SalesApp.IntegrationTests/Contracts/ContractsControllerTests.cs` — Teste de integração para paginação e ordenação decrescente em `/api/contracts/user/{userId}`.
- `client/sales-dash/src/services/contractService.ts` — Suporte a `page` e `pageSize` em `getUserContracts`.
- `client/sales-dash/src/services/contractService.test.ts` — Testes unitários para `getUserContracts` paginado.
- `client/sales-dash/src/components/MyContractsPage.tsx` — Integração de estado de paginação, reset de página em filtros e renderização do componente `Pagination` no topo e rodapé.

## [2026-11-02] — Reorganização do Menu Lateral: Extração Power Bi sob Importação e Restrita a Superadmin

### Contexto & Motivação
A funcionalidade de extração automatizada de dados do Power BI (`#/scrapes`) estava anteriormente alocada sob a seção de "Dados & Relatórios" e com o rótulo "Extração PowerBI", visível para perfis de administrador. Para alinhar o fluxo conceitual (processos de importação/extração de dados agrupados na mesma categoria) e restringir o acesso operacional a funcionalidades sensíveis de scraping, o item foi realocado para o grupo "Importação", renomeado para "Extração Power Bi" e sua visibilidade no menu lateral passou a ser exclusiva para usuários do tipo `superadmin`.

### Funcionalidades & Arquitetura
1. **Realocação e Rótulo no Menu Lateral (`Menu.tsx`)**:
   - O item de navegação para `#/scrapes` foi transferido de "Dados & Relatórios" para o grupo expansível "Importação", posicionado imediatamente abaixo de "Histórico de Importação".
   - Rótulo atualizado para `"Extração Power Bi"`.
   - O grupo pai "Importação" agora também permanece visível e abre automaticamente ao navegar em rotas de scraping (`#/scrapes`), além de estar acessível a usuários com o perfil `superadmin`.
2. **Restrição de Visibilidade Exclusiva para Superadmin**:
   - A visibilidade de `Extração Power Bi` no menu lateral é condicionada estritamente ao perfil `superadmin` (`userRole === 'superadmin' || userRole === UserRole.SUPERADMIN || hasPermission('system:superadmin')`), permanecendo oculta para perfis comuns e administradores regulares.
3. **Validação E2E Automatizada (`scrape_credentials.spec.ts`)**:
   - Cenários de teste atualizados para autenticação com credenciais de `superadmin`.
   - Novo teste automatizado cobrindo a presença do subitem "Extração Power Bi" dentro de "Importação" para `superadmin` e garantindo que ele não é visível para o perfil `admin`.

### Arquivos Modificados
- `client/sales-dash/src/components/Menu.tsx` — Realocação do item `Extração Power Bi` para o grupo expansível `Importação`, atualização do rótulo e restrição de visibilidade para `superadmin`.
- `client/e2e-test/e2e/scrape_credentials.spec.ts` — Ajuste de autenticação para `superadmin` e novo teste de visibilidade condicional do menu.
- `FEATURES.md` — Documentação da reorganização do menu lateral.

## [2026-11-03] — Autenticação do Super Admin via Variável de Ambiente (`SUPERADMIN_PASSWORD`)

### Contexto & Motivação
Em ambientes de produção com banco SQLite persistente (`SalesApp.db`), ações acidentais na rota pública de recuperação de senha (`/api/users/forgot-password`) ou alterações prévias sobrescreviam o `PasswordHash` do superadmin por uma senha aleatória enviada por e-mail, podendo bloquear o acesso legítimo do administrador principal. Para prover imunidade contra redefinições acidentais, recuperação imediata de desastres e total controle sobre as credenciais de emergência, a autenticação do Super Admin (`superadmin@salesapp.com` ou configurado via `MasterSuperAdminEmail`) foi desacoplada do hash armazenado no banco e passou a ser gerenciada diretamente via variável de ambiente `SUPERADMIN_PASSWORD` (`.env`).

### Funcionalidades & Arquitetura
1. **Validação Autoritativa via `SUPERADMIN_PASSWORD`**:
   - No login (`UsersController.Login` e `AuthController.GetToken`), para o usuário Master Super Admin, a senha informada é comparada diretamente com o valor da variável de ambiente `SUPERADMIN_PASSWORD` (lida via `IConfiguration`, `AdminInfoOptions` ou `Environment.GetEnvironmentVariable`).
   - Em ambientes de desenvolvimento e testes locais/CI onde a variável não esteja preenchida, o sistema adota automaticamente o padrão `"string"`, garantindo compatibilidade total com as suítes de testes automatizados.
   - Ao realizar o login com sucesso pela senha de ambiente, o `PasswordHash` no banco SQLite é automaticamente sincronizado com o novo hash para manter a integridade referencial.
2. **Blindagem contra Redefinição Pública (`forgot-password`)**:
   - `POST /api/users/forgot-password` verifica se o e-mail informado pertence ao Master Super Admin. Em caso positivo, ignora qualquer sobrescrita de hash ou geração de senha temporária, retornando a mensagem genérica padrão para evitar enumeração de contas.
3. **Bloqueio de Alteração via Interface e API de Usuários**:
   - `PUT /api/users/{id}` e `POST /api/users/{id}/reset-password` rejeitam tentativas de alterar a senha do Super Admin via UI/API, retornando erro explicativo de que a credencial é gerida exclusivamente via variável de ambiente (`SUPERADMIN_PASSWORD`).
4. **Mapeamento em Docker Compose**:
   - `docker-compose.yml`, `docker-compose.prod.yml` e `docker-compose.e2e.yml` mapeiam a variável `SUPERADMIN_PASSWORD=${SUPERADMIN_PASSWORD:-string}` para repassar o valor do `.env` diretamente para a API.

### Arquivos Modificados
- `SalesApp.Api/Models/Configuration/AdminInfoOptions.cs` — Adição da propriedade `SuperAdminPassword`.
- `SalesApp.Api/Controllers/UsersController.cs` — Validação prioritária de `SUPERADMIN_PASSWORD`, blindagem de `forgot-password`, e bloqueio em `UpdateUser` e `ResetPassword`.
- `SalesApp.Api/Controllers/AuthController.cs` — Validação prioritária de `SUPERADMIN_PASSWORD` no endpoint OAuth de token.
- `docker-compose.yml`, `docker-compose.prod.yml`, `docker-compose.e2e.yml` — Mapeamento da variável `SUPERADMIN_PASSWORD`.
- `.env` — Adição da chave `SUPERADMIN_PASSWORD=string`.
- `SalesApp.IntegrationTests/Users/SuperAdminPasswordEnvTests.cs` — Suíte de testes de integração cobrindo login com hash divergente, bloqueio com senha errada, proteção em forgot-password e bloqueio em rotas de alteração de senha.

## [2026-11-03] — Acesso do Admin ao Plano de Carreira (1º Nível) e Exclusividade de "Meu Plano de Carreira" para Usuário

### Contexto & Motivação
Anteriormente, administradores (`admin`) visualizavam apenas o item "Meu Plano de Carreira" e o grupo "Plano de Carreira" era restrito exclusivamente ao `superadmin`. Para permitir que os administradores acompanhem a performance de si próprios e de sua equipe direta de consultores, o acesso ao "Plano de Carreira" foi estendido ao perfil `admin` com escopo estrito de primeiro nível (`ParentUserId == admin.Id` + o próprio Admin), enquanto o item "Meu Plano de Carreira" passou a ser exclusivo para o perfil comum de usuário (`user`).

### Funcionalidades & Arquitetura
1. **Regras de Visibilidade no Menu Lateral (`Menu.tsx`)**:
   - **`superadmin`**: Vê o grupo expansível *"Plano de Carreira"* (Performance do Consultor e Lista de consultores) com escopo global/irrestrito. Não vê *"Meu Plano de Carreira"*.
   - **`admin`**: Vê o grupo expansível *"Plano de Carreira"* (Performance do Consultor e Lista de consultores). Não vê *"Meu Plano de Carreira"*.
   - **`user`**: Vê exclusivamente o item *"Meu Plano de Carreira"*. Não vê o grupo *"Plano de Carreira"*.
2. **Escopo Hierárquico de 1º Nível no Backend (`CareerPlanController.cs`)**:
   - Controller anotada com `[Authorize(Roles = "SuperAdmin,superadmin,Admin,admin")]`.
   - Método auxiliar de autorização valida se o chamador é `SuperAdmin` (acesso irrestrito) ou se o `targetUserId` corresponde ao próprio Admin autenticado ou a um subordinado direto (`ParentUserId == currentUserId`).
   - `GET /api/career-plan/users/{userId}` e `GET /api/career-plan/users/{userId}/contracts-rt`: Retornam `403 Forbidden` se o Admin tentar acessar usuários fora do seu 1º nível.
   - `GET /api/career-plan/consultants`: Para Admins, filtra a listagem para conter estritamente o próprio Admin e seus consultores diretos de 1º nível ativos.
   - `POST /api/career-plan/consultants/recalculate`: Autorizado para Admins e SuperAdmins.
3. **Comportamento na Interface do Usuário**:
   - Em `CareerPlanPage.tsx`, Admins têm a si próprios pré-selecionados por padrão ao entrar na tela sem parâmetro na URL (`#/career-plan?userId={adminId}`), e o dropdown de seleção contém apenas o Admin e seus consultores diretos de 1º nível.
   - Em `CareerPlanConsultantsPage.tsx`, a tabela exibe a equipe direta do Admin com todos os filtros e ordenações funcionando perfeitamente.

### Arquivos Modificados
- `SalesApp.Api/Controllers/CareerPlanController.cs` — Autorização para Admin, validação de escopo hierárquico de 1º nível e filtragem de consultores.
- `client/sales-dash/src/components/Menu.tsx` — Reestruturação de visibilidade do menu por perfil.
- `client/sales-dash/src/components/CareerPlanPage.tsx` — Suporte a Admin, filtragem de usuários no select e pré-seleção automática do próprio Admin.
- `SalesApp.IntegrationTests/CareerPlan/CareerPlanControllerTests.cs` — Testes de integração cobrindo acesso, restrição 403 fora de escopo e listagem filtrada para Admin.
- `client/e2e-test/e2e/my_career_plan.spec.ts` — Testes E2E validando a visibilidade de menu e navegação para Admin, Superadmin e User.








## [2026-11-03] — Prevenção de Sleep Restrita ao `test.sh` (skill `test-and-fix`)

### Contexto & Motivação
O uso de `caffeinate -dimsu` mantinha o computador acordado (principalmente por `-u`, `-d`, `-s`). O inibidor deve valer apenas durante a execução do `./test.sh`.

### Funcionalidades & Arquitetura
- macOS: `caffeinate -i ./test.sh <alvo>` (encerra junto com o comando, nunca em background).
- Linux (systemd): `systemd-inhibit --what=idle ./test.sh <alvo>`; sem systemd, execução direta.
- Removido o fallback `||` que reexecutava os testes em caso de falha.

### Arquivos Modificados
- `.agents/skills/test-and-fix/SKILL.md` — Comandos de execução com inibidor de sleep escopado.

## [2026-11-03] — Destaque das Métricas Consolidadas Usadas em Requisitos de Promoção

### Contexto & Motivação
Na tela de Plano de Carreira, o usuário não sabia quais "Métricas Consolidadas" alimentam os "Requisitos para Promoção". Antes, só "Prod. Ativa 12m" tinha destaque fixo (lilás), independente das regras.

### Funcionalidades & Arquitetura
- **API**: cada requisito agora devolve `rawMetricKey` (ex.: `strictRetention15m`, `activeProduction12mMinPaid2`), derivado da própria regra por `CareerRawMetricKey.From` (função pura). Retorna `null` quando nenhum card representa a condição.
- **UI**: cards cujo `key` está em `evaluation.requirements[].rawMetricKey` recebem a cor azul (`.career-plan-metric-box.requirement`) e um ícone de escudo; os demais permanecem cinza.
- **Legenda** sempre visível abaixo do subtítulo: "Métrica usada em um requisito de promoção".
- Os 12 blocos repetidos foram substituídos pelo componente `MetricBox` + definições em `careerPlanMetrics.ts`; o destaque lilás fixo foi removido.

### Arquivos Modificados
- `SalesApp.Api/CareerPlan/CareerRawMetricKey.cs` (novo), `CareerRuleEvaluator.cs`, `DTOs/CareerPlanDTOs.cs`, `Services/CareerPlanService.cs`
- `client/sales-dash/src/components/careerPlanMetrics.ts` (novo), `CareerPlanEvaluationView.tsx`, `CareerPlanPage.css`, `services/careerPlanService.ts`
- `SalesApp.IntegrationTests/CareerPlan/CareerRawMetricKeyTests.cs` (novo)
- `client/e2e-test/e2e/my_career_plan.spec.ts` — valida legenda e cards destacados.

## [2026-11-05] — Remoção de ContractType, Segmento em Grupos e CRUD de Grupos (`/#/groups`)

### Contexto & Motivação
A coluna `ContractType` da tabela `Contracts` continha dados imprecisos e foi removida do modelo e do banco de dados. O conceito de segmento agora pertence exclusivamente ao **Grupo**, onde cada grupo pode ser opcionalmente categorizado em um segmento numérico (1: Lar, 2: Motores, 3: Serviços). Além disso, foi disponibilizada a tela de CRUD para gerenciamento de Grupos através da URL `/#/groups` (sem link visível no menu lateral). No cadastro e edição de contratos, o antigo campo editável "Tipo de Contrato" foi substituído pelo campo "Segmento", exibido como somente leitura e derivado dinamicamente do Grupo associado ao contrato.

### Funcionalidades & Arquitetura
1. **Banco de Dados & Migração SQLite**:
   - Migração `20261105180000_RemoveContractTypeAndAddGroupSegment` executada com padrão de *Table Rebuild* do SQLite (`suppressTransaction: true`), removendo com segurança a coluna `ContractType` da tabela `Contracts` e preservando todos os índices, chaves estrangeiras e integridade de dados.
   - Adicionada a coluna `Segment` (`INTEGER NULL`) à tabela `Groups`.
2. **Backend**:
   - Criado o enum/helper centralizado [`Segment.cs`](file:///Users/hudson/development/sales-dash/SalesApp.Api/Models/Segment.cs) (1 = Lar, 2 = Motores, 3 = Serviços).
   - Atualizados os modelos [`Contract.cs`](file:///Users/hudson/development/sales-dash/SalesApp.Api/Models/Contract.cs) e [`Group.cs`](file:///Users/hudson/development/sales-dash/SalesApp.Api/Models/Group.cs).
   - Atualizados DTOs [`GroupRequest.cs`](file:///Users/hudson/development/sales-dash/SalesApp.Api/DTOs/GroupRequest.cs), [`GroupResponse.cs`](file:///Users/hudson/development/sales-dash/SalesApp.Api/DTOs/GroupResponse.cs) e [`ContractResponse.cs`](file:///Users/hudson/development/sales-dash/SalesApp.Api/DTOs/ContractResponse.cs).
   - Endpoints de Grupos (`GroupsController`) suportam listagem com filtro inativo (`includeInactive`), criação com segmento, edição de segmento e status, e desativação/reativação.
   - Exportação Excel (`ExportService.cs`) substituiu o cabeçalho "Tipo" por "Segmento" com os valores textuais correspondentes.
3. **Frontend**:
   - Nova página de CRUD [`GroupsPage.tsx`](file:///Users/hudson/development/sales-dash/client/sales-dash/src/components/GroupsPage.tsx) com listagem, busca por texto, filtro de status (ativos/inativos/todos), criação, edição e desativação/reativação.
   - Rotas `#/groups` e `#/grupos` configuradas no [`App.tsx`](file:///Users/hudson/development/sales-dash/client/sales-dash/src/App.tsx), mantendo o menu lateral ([`Menu.tsx`](file:///Users/hudson/development/sales-dash/client/sales-dash/src/components/Menu.tsx)) limpo sem o item.
   - Formulário de contrato ([`ContractForm.tsx`](file:///Users/hudson/development/sales-dash/client/sales-dash/src/components/ContractForm.tsx)) com campo "Segmento" como somente leitura vinculado ao grupo selecionado.
   - Listagens de contratos ([`ContractsPage.tsx`](file:///Users/hudson/development/sales-dash/client/sales-dash/src/components/ContractsPage.tsx), [`MyContractsPage.tsx`](file:///Users/hudson/development/sales-dash/client/sales-dash/src/components/MyContractsPage.tsx)) exibindo a coluna "Segmento".

### Arquivos Modificados / Criados
- `SalesApp.Api/Models/Segment.cs` — Enum e métodos de extensão para Segmento.
- `SalesApp.Api/Models/Contract.cs` e `Group.cs` — Atualização das entidades.
- `SalesApp.Api/Migrations/20261105180000_RemoveContractTypeAndAddGroupSegment.cs` — Migração SQLite com table rebuild.
- `SalesApp.Api/Controllers/GroupsController.cs`, `ContractsController.cs`, `AdminToolsController.cs`, `UsersController.cs` — Controllers e mapeamentos.
- `client/sales-dash/src/types/Segment.ts` — Tipos e labels de Segmento no frontend.
- `client/sales-dash/src/components/GroupsPage.tsx` — Nova tela CRUD de Grupos.
- `client/sales-dash/src/components/ContractForm.tsx` — Campo Segmento somente leitura.
- `client/sales-dash/src/App.tsx` — Roteamento de `#/groups`.
- `SalesApp.IntegrationTests/Groups/GroupsControllerIntegrationTests.cs` — Testes de integração de grupos.

## [2026-11-11] — Menu de Grupos para Superadmin, Badge de Grupos Sem Segmento e Exportação XLSX (`/#/groups`)

### Contexto & Motivação
Superadmins precisavam de acesso direto à página `/#/groups` pelo menu lateral, visibilidade rápida de quantos grupos ativos ainda estão sem segmento definido e exportação em planilha `.xlsx` fiel à tabela exibida na tela.

### Funcionalidades & Arquitetura
1. **Item de Menu Exclusivo para Superadmin (`Menu.tsx`)**:
   - Adicionado o link **Grupos** (`#/groups`, `data-testid="nav-groups"`) visível apenas quando `hasPermission('system:superadmin') || userRole === UserRole.SUPERADMIN`.
   - Ao carregar o menu para superadmins, consulta `getGroups(false)` e calcula via helper puro [`countActiveGroupsWithoutSegment`](file:///Users/hudson/development/sales-dash/client/sales-dash/src/services/contractService.ts) quantos grupos ativos possuem `segment == null`.
   - Quando a contagem é maior que zero, exibe `<Badge size="xs" circle color="red">{unassignedGroupsCount}</Badge>` em `rightSection` (mesmo padrão visual de **Solicitações**).
2. **Exportação XLSX Fiel à Tabela (`/#/groups`)**:
   - Backend [`GroupsController.ExportGroupsXlsx`](file:///Users/hudson/development/sales-dash/SalesApp.Api/Controllers/GroupsController.cs) (`GET /api/groups/export-xlsx?status=...&search=...`) utiliza [`GroupTableHelper`](file:///Users/hudson/development/sales-dash/SalesApp.Api/Utils/GroupTableHelper.cs) para aplicar o mesmo filtro (`active` / `inactive` / `all` e busca por nome, descrição ou segmento), mesma ordenação (`segment == null` primeiro, depois segmento numérico e ordenação alfanumérica natural `pt-BR` por nome) e mesmas colunas (`ID`, `Nome`, `Descrição`, `Segmento`, `Comissão`, `Status`).
   - Frontend [`GroupsPage.tsx`](file:///Users/hudson/development/sales-dash/client/sales-dash/src/components/GroupsPage.tsx) exibe o botão **Exportar XLSX** (`ExportButton`) no cabeçalho, enviando os filtros ativos e baixando `grupos.xlsx`.

### Arquivos Modificados / Criados
- `client/sales-dash/src/components/Menu.tsx`, `Menu.test.tsx` — Item **Grupos** para superadmin e badge de grupos ativos sem segmento.
- `client/sales-dash/src/services/contractService.ts`, `contractService.test.ts` — `exportGroupsXlsx` e `countActiveGroupsWithoutSegment`.
- `client/sales-dash/src/components/GroupsPage.tsx`, `GroupsPage.test.tsx` — Botão e fluxo de exportação XLSX.
- `SalesApp.Api/Utils/GroupTableHelper.cs`, `SalesApp.Tests/GroupTableHelperTests.cs` — Filtragem, ordenação natural e geração de XLSX.
- `SalesApp.Api/Controllers/GroupsController.cs`, `SalesApp.IntegrationTests/Groups/GroupsControllerIntegrationTests.cs` — Endpoint `GET /api/groups/export-xlsx` e testes de integração.

---

## [2026-12-09] — Feature Flags Globais e Painel Admin (`/#/admin-tools/feature-flags`)

### Contexto & Motivação
Permitir o controle dinâmico de funcionalidades em produção via interface administrativa em **Ferramentas Admin → Feature Flags**, iniciando em nível global (com contrato preparado para overrides por usuário no futuro), sem necessidade de seed no banco de dados.

### Comportamento e Regras
- **Sem Seed / Padrão `false`**:
  - A tabela `FeatureFlags` inicia vazia. Qualquer flag não cadastrada no banco retorna `false` por padrão para usuários comuns.
  - O SuperAdmin cria, edita, alterna (`Switch`) e remove flags dinamicamente pela tela `/#/admin-tools/feature-flags`, que também oferece botões rápidos para cadastrar as chaves conhecidas pelo sistema.
- **Bypass de SuperAdmin**:
  - Usuários SuperAdmin (`superadmin@salesapp.com`, `superadmin@test.com` ou role `superadmin`) sempre visualizam todas as funcionalidades liberadas (`isFeatureEnabled(key)` retorna `true`), independentemente do estado cadastrado da flag.
- **Bloqueio Somente no Frontend**:
  - `import_wizard`: oculta o item **Assistente de Importação** (`#/import-wizard`) no menu lateral (`Menu.tsx`) e redireciona para `#/home` via `FeatureRouteGuard` em `App.tsx` caso a rota seja acessada diretamente.
  - `create_contract`: oculta os botões **Criar** e **Criar Primeiro Contrato** em `#/contracts` (`ContractsPage.tsx`), mantendo a edição e listagem de contratos funcionando normalmente.

### Arquitetura & Arquivos Modificados / Criados
- **Backend (`SalesApp.Api`)**:
  - `Models/FeatureFlag.cs`, `DTOs/FeatureFlagDTOs.cs` — Entidade `FeatureFlag` e DTOs de validação (`Key` única com regex `^[a-z0-9][a-z0-9_-]*$`).
  - `Data/AppDbContext.cs` e `Migrations/20261209170500_AddFeatureFlagsTable.cs` — Tabela `FeatureFlags` com índice único em `Key`.
  - `Controllers/FeatureFlagsController.cs` — Endpoints `GET /api/feature-flags` (`[Authorize]`, retorna mapa `{ [key]: bool }`) e CRUD admin em `/api/feature-flags/admin` (restrito a SuperAdmin).
- **Frontend (`client/sales-dash`)**:
  - `src/constants/featureFlags.ts` — Chaves `FEATURE_FLAGS.IMPORT_WIZARD` (`import_wizard`) e `FEATURE_FLAGS.CREATE_CONTRACT` (`create_contract`) e metadados `KNOWN_FEATURE_FLAGS`.
  - `src/services/apiService.ts` — Métodos de consulta e gerenciamento admin de feature flags.
  - `src/contexts/FeatureFlagsContext.tsx` — `FeatureFlagsProvider` e hook `useFeatureFlags` com bypass de SuperAdmin.
  - `src/components/AdminTools/FeatureFlagsTool.tsx` — Tela de gerenciamento dinâmico de flags.
  - `src/components/Menu.tsx`, `src/App.tsx`, `src/components/ContractsPage.tsx` — Integração de menu, guarda de rota e botões condicionais.
- **Testes**:
  - `SalesApp.Tests/FeatureFlagsControllerTests.cs` — Testes unitários do controller (leitura sem seed, CRUD, chave duplicada, `Forbid` para não-SuperAdmin).
  - `client/sales-dash/src/contexts/FeatureFlagsContext.test.tsx` e `client/sales-dash/src/components/ContractsPage.test.tsx` — Testes unitários do contexto e ocultação dos botões em Contratos.

---

## [2026-12-17] — Modalidade Alternativa de Qualificação do PIN por Retenção (84% em 2 parcelas)

### Visão Geral
Para os níveis `Alef`, `Beth` e `Guimel` do Plano de Carreira, foi adicionada a regra alternativa de qualificação do PIN baseada na planilha de performance (`per-leandro-joana.xlsx`), permitindo que o consultor atinja a meta de produção mesmo sem bater 100% em contratos comercializados (≥ 2 parcelas pagas).

### Regras de Qualificação (`career-plan.json`)
A avaliação de produção passa a aceitar **uma** das duas modalidades (`any` / OU), combinada com a retenção estrita de 15 meses:
1. **Modalidade Principal (atual):**
   - `commercializedContracts` (12 meses, `minAgeMonths: 2`) $\ge$ **100% da meta** (`targetLevel.salesGoal`).
2. **Modalidade Alternativa (84% por Retenção):**
   - **Produção Anual Bruta** (`production`, 12 meses) $\ge$ **100% da meta** (`targetLevel.salesGoal`); **E**
   - **Retenção 2 meses** (`commercializedContracts`, 12 meses, `minAgeMonths: 2`) $\ge$ **84% da meta** (`targetLevel.salesGoal` com `multiplier: 0.84`).
3. **Retenção Obrigatória:**
   - `strictRetention` (15 meses) $\ge$ `targetLevel.retention` (ex.: `79%`).

### Arquitetura & Arquivos Modificados / Criados
- **Motor de Regras (`SalesApp.Api/CareerPlan/`)**:
  - `CareerPlanConfig.cs`, `CareerPlanConfigParser.cs`, `CareerPlanConfigValidator.cs` — Suporte e validação de `"multiplier"` positivo em referências `value.ref`.
  - `CareerRuleEvaluator.cs` — Aplicação do `Multiplier` em `ResolveTargetValue` e propagação de `IsAlternative` nos ramos secundários de nós `Any`.
  - `career-plan.json` — Inclusão do grupo `any` (principal OU alternativa 84%) para `Alef`, `Beth` e `Guimel`.
- **DTOs, Serviço & Snapshot (`SalesApp.Api/`)**:
  - `DTOs/CareerPlanDTOs.cs`, `Services/CareerPlanService.cs`, `CareerPlan/Repositories/DynamoDbCareerPlanSnapshotRepository.cs` — Exposição de `AllPassed`, `IsAlternative`, `Production12m`, `ProductionMet` e `QualifiedViaRetentionRule`.
- **Frontend (`client/sales-dash/src/`)**:
  - `services/careerPlanService.ts` — Tipagem atualizada para os novos campos.
  - `components/CareerPlanEvaluationView.tsx` — Badge consolidado `Qualificado` / `Em progresso` no cabeçalho de requisitos e badge `OU (Alt. 84%)` nos requisitos alternativos.
  - `components/CareerPlanConsultantsPage.tsx` — Filtro *"Meta de produção atingida (≥ 100%)"* considerando `productionMet` e badge `84% Ret.` para consultores qualificados pela modalidade alternativa.
- **Testes**:
  - `SalesApp.Tests/CareerPlan/CareerPlanConfigParserTests.cs` e `CareerRuleEvaluatorTests.cs` — Testes unitários do `multiplier` e limites da regra alternativa.
  - `client/e2e-test/e2e/career_plan_alternative_retention_rule.spec.ts` (registrado em `tear-3b-admin` no `playwright.config.ts`) — Validação E2E da qualificação pelos 84%, falhas abaixo de 84% ou abaixo de 100% bruto, e exibição/filtro na tela de Performance do Consultor.
