# KRT Bank: API de Contas

[![CI](https://github.com/gustavohrgomes/krt-bank/actions/workflows/ci.yml/badge.svg)](https://github.com/gustavohrgomes/krt-bank/actions/workflows/ci.yml)

API REST de Onboarding do banco KRT para gerenciar o ciclo de vida das Contas dos clientes: Abertura, leitura, listagem, Alteração (nome do Titular e Status) e Remoção lógica. Cada mudança vira um evento de integração (`AccountOpened`, `AccountChanged`, `AccountRemoved`) gravado num Transactional Outbox na mesma transação da Conta e publicado em exchanges fanout do RabbitMQ, de onde as Áreas consumidoras (Prevenção a Fraude, Cartões...) recebem o aviso. A leitura por ID passa por um cache em duas camadas para que cada Conta seja lida do banco no máximo uma vez por dia.

Stack: .NET 10, ASP.NET Core MVC, PostgreSQL (EF Core), Wolverine 6 (mediator, Outbox e RabbitMQ), FusionCache (memória + Redis), Serilog e OpenTelemetry com Aspire Dashboard.

O enunciado original está em [`Teste-BTG.md`](Teste-BTG.md). As decisões estruturais estão nas ADRs: [0001 (Wolverine + Outbox + RabbitMQ)](docs/adr/0001-wolverine-outbox-rabbitmq.md), [0002 (FusionCache + invalidação via Outbox)](docs/adr/0002-fusioncache-invalidacao-via-outbox.md) e [0003 (ordem dos eventos tratada no consumidor)](docs/adr/0003-ordem-dos-eventos-no-consumidor.md).

## Sumário

1. [Como rodar](#como-rodar)
2. [Redução do custo de leitura](#redução-do-custo-de-leitura)
3. [Arquitetura](#arquitetura)
4. [Eventos](#eventos)
5. [Mapa do enunciado](#mapa-do-enunciado)
6. [Testes](#testes)
7. [Decisões e desvios](#decisões-e-desvios)
8. [Alternativas consideradas](#alternativas-consideradas)
9. [Em produção, eu faria](#em-produção-eu-faria)

## Como rodar

Pré-requisitos: Docker (com Docker Compose). Para o modo de desenvolvimento, também o SDK do .NET 10 (`global.json` fixa a linha `10.0.x`).

### Modo 1: tudo no Docker (um comando)

```bash
docker compose up --build
```

Sobe PostgreSQL, RabbitMQ, Redis, Aspire Dashboard, a API e o worker de exemplo. A API aplica as migrações na subida (`Database__ApplyMigrationsOnStartup=true` no compose) e só fica saudável depois que `/health/ready` responde.

| O quê | Endereço |
|---|---|
| API | http://localhost:8080 (`/api/v1/accounts`) |
| Health | http://localhost:8080/health/live e http://localhost:8080/health/ready |
| RabbitMQ (UI de gestão) | http://localhost:15672 (usuário `krtbank`, senha `krtbank`) |
| Aspire Dashboard (traces, métricas, logs) | http://localhost:18888 (sem login) |
| PostgreSQL / Redis | `localhost:5432` (`krtbank`/`krtbank`, banco `krtbank`) / `localhost:6379` |

Logs do worker (é onde se vê o fan-out para as Áreas):

```bash
docker compose logs -f worker
```

Para derrubar tudo e apagar o banco:

```bash
docker compose down -v
```

No compose os serviços rodam como `Production`: os logs saem em JSON compacto (com `@tr`/`@sp` de TraceId/SpanId) e o Scalar/OpenAPI não é exposto. Para explorar o contrato no Scalar, use o modo 2.

As credenciais do compose estão em claro de propósito: é uma demo local.

### Modo 2: só a infra no Docker, API e worker com `dotnet run`

```bash
docker compose up postgres rabbitmq redis aspire-dashboard
dotnet run --project src/KrtBank.Accounts.Api
dotnet run --project src/KrtBank.Consumers.Sample    # em outro terminal
```

- A API sobe em http://localhost:5113 (perfil `http`, ambiente `Development`). Os `appsettings.Development.json` apontam para `localhost` e ligam as migrações na subida.
- Scalar: http://localhost:5113/scalar. OpenAPI: http://localhost:5113/openapi/v1.json. Só existem em `Development`.
- Os logs saem em texto no console.
- Nada é exportado para o Aspire Dashboard a menos que a variável `OTEL_EXPORTER_OTLP_ENDPOINT` esteja definida. Para ver traces e logs no dashboard, defina-a antes do `dotnet run` (o compose expõe o OTLP gRPC do dashboard na porta 4317 do host):

  ```bash
  export OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4317        # bash
  $env:OTEL_EXPORTER_OTLP_ENDPOINT = "http://localhost:4317"      # PowerShell
  ```

### Exercitando a API: o arquivo `.http`

[`src/KrtBank.Accounts.Api/KrtBank.Accounts.Api.http`](src/KrtBank.Accounts.Api/KrtBank.Accounts.Api.http) traz o fluxo completo, pronto para o Visual Studio, o Rider ou a extensão REST Client do VS Code:

1. Abertura (201 + `Location` + `ETag`; publica `AccountOpened`);
2. leitura (cache miss: consulta o banco e preenche o cache);
3. leitura de novo (cache hit: nenhuma consulta ao banco);
4. troca do nome do Titular com `If-Match` (204 + novo `ETag`; publica `AccountChanged` e invalida o cache);
5. desativação (204; publica `AccountChanged` com `change = Deactivated`);
6. Remoção (204; publica `AccountRemoved`);
7. leitura depois da Remoção (404 `account.not_found`);
8. `/health/live` e `/health/ready`.

O `@baseUrl` padrão é o do compose (`http://localhost:8080`); com `dotnet run`, troque para `http://localhost:5113`. Não há seed. O CPF é único, inclusive para Contas Removidas, então repetir o fluxo exige outro CPF válido em `@cpf` ou um banco novo (`docker compose down -v`).

Enquanto o fluxo roda, dá para ver:

- **Worker**: `docker compose logs -f worker` mostra `fraud-prevention received AccountOpened ...` e `cards received AccountOpened ...` para a mesma Abertura, e depois só Prevenção a Fraude recebendo `AccountChanged` e `AccountRemoved`.
- **RabbitMQ** (http://localhost:15672, aba *Exchanges*/*Queues*): os exchanges `krtbank.accounts.account-{opened,changed,removed}.v1` e as filas das Áreas ligadas a eles.
- **Aspire Dashboard** (http://localhost:18888): um único trace que vai de `POST api/v1/accounts` ao handler `OpenAccount`, ao envio pelo Outbox e às duas recepções no worker (Cartões e Prevenção a Fraude). As métricas aparecem depois do primeiro intervalo de exportação (60 s), incluindo hit/miss da FusionCache.

## Redução do custo de leitura

**Resposta direta:** a leitura de Conta por ID passa por um cache em duas camadas (FusionCache: L1 em memória em cada instância e L2 no Redis/ElastiCache, com backplane entre as instâncias). Uma Conta já consultada é servida do cache por 24h (+ jitter de até 2h), então cada Conta vai ao PostgreSQL no máximo uma vez por dia, por mais que as Áreas a consultem. A correção não depende do TTL: toda Alteração ou Remoção remove a entrada a partir do próprio evento que sai do Outbox. Decisão completa: [ADR 0002](docs/adr/0002-fusioncache-invalidacao-via-outbox.md).

### Fluxo de leitura

```mermaid
flowchart TD
    A["GET /api/v1/accounts/{id}"] --> B["GetAccount handler<br/>IAccountQueries = CachedAccountQueries"]
    B --> C{"L1 em memória<br/>conta:{id}:v1"}
    C -- hit --> R["200 + ETag"]
    C -- miss --> D{"L2 Redis"}
    D -- hit --> E["grava no L1"] --> R
    D -- "miss ou Redis fora (fail-open)" --> F["PostgreSQL<br/>1 consulta por instância (anti-stampede)"]
    F -- "Conta encontrada" --> G["grava em L1 + L2<br/>TTL 24h + jitter até 2h"] --> R
    F -- "inexistente ou Removida" --> H["404 account.not_found<br/>(não é cacheado)"]
```

### Os detalhes

- **24h + jitter, e não "até a meia-noite".** "Mesmo dia" poderia ser lido como expirar tudo às 00:00. O custo é o mesmo (uma leitura por Conta por dia), mas expirar à meia-noite concentra todas as expirações num instante e gera um pico de consultas no banco. Com `Duration = 24h` e `JitterMaxDuration = 2h` (`Infrastructure/Caching/AccountCaching.cs`), as expirações se espalham. O TTL fica só como limite de memória e rede de segurança, porque a correção vem da invalidação.
- **Invalidação via Outbox.** `AccountChanged` e `AccountRemoved` são roteados, além do RabbitMQ, para a fila local durável `account-cache-invalidation`. O `AccountCacheInvalidationHandler` consome o evento e chama `RemoveAsync` na chave, o que limpa L1 e L2 e avisa as outras instâncias pelo backplane. A invalidação herda a garantia at-least-once da publicação: se o processo cair depois do commit, o evento ainda está no Outbox e a remoção acontece quando ele voltar. Há uma janela de milissegundos entre o commit e a remoção, aceita e documentada na ADR 0002. Como uma leitura fria que carregou a versão anterior pode gravá-la de volta depois da remoção, cada invalidação agenda uma segunda verificação (`RecheckAccountCache`, 5 s depois) que remove a entrada se ela ainda for mais antiga que o `accountVersion` do evento. Uma cópia obsoleta dura no máximo cerca de 5 s.
- **Invalidação estrita, leitura tolerante.** A remoção só é confirmada quando o Redis a confirma. Por padrão a FusionCache engole a falha do L2/backplane, registra um aviso e guarda a remoção numa fila de *auto-recovery* em memória, que se perde num restart: o handler "terminaria com sucesso", a mensagem durável sairia da fila e, quando o Redis voltasse com a cópia antiga, a API serviria a versão anterior até o TTL (~26h). Por isso `AccountCache.RemoveAsync` e `EvictIfStaleAsync` usam, só nessa chamada, `ReThrowDistributedCacheExceptions`/`ReThrowBackplaneExceptions` com as operações em primeiro plano e sem timeout, e o recheck confere o L2 diretamente (uma cópia atual no L1 desta instância não diz nada sobre o Redis). A falha vira exceção, e a política de erro da fila (`AccountCacheInvalidationHandler.Configure`) tenta de novo: 3 vezes em memória (100 ms, 500 ms, 2 s) para um soluço do Redis e, depois, retentativas agendadas na caixa de entrada durável (5 s, 15 s, 30 s e então a cada 1 min, sem limite). A mensagem nunca vai para a dead letter por causa do Redis, porque descartá-la deixaria a cópia obsoleta no Redis por um dia inteiro. Assim a remoção sobrevive a restarts e a quedas longas do Redis, e a cópia obsoleta dura no máximo cerca de 1 min depois que o Redis volta. As leituras seguem *fail-open*.
- **Fail-safe.** Com o banco fora, uma entrada vencida pelo TTL ainda é servida por até ~2h (`FailSafeMaxDuration = Duration + 2h`). A invalidação usa sempre `Remove`, nunca `Expire`, para que uma Conta alterada ou removida nunca volte pelo fail-safe.
- **Fail-open.** Com o Redis fora, a leitura cai para o L1 ou para o banco e gera um log de aviso; a API não cai. A conexão usa `AbortOnConnectFail = false` e `BacklogPolicy.FailFast`, para que cada leitura não espere o timeout de 5 s do Redis. `/health/ready` reporta `Degraded` (HTTP 200) nesse caso.
- **Cache stampede.** Muitas leituras simultâneas da mesma Conta fria geram uma única consulta por instância.
- **Métricas de hit/miss.** A instrumentação OpenTelemetry da FusionCache exporta os contadores de hit/miss (e spans das operações de L2 e backplane) para o Aspire Dashboard. Comparar hits e misses com as consultas do Npgsql mostra quanto do tráfego deixou de ir ao banco.
- **Fora do escopo.** Não há cache negativo (404), cache da listagem nem da busca por CPF. Do lado das Áreas, HTTP caching com `ETag`/`If-None-Match` seria um complemento (veja [Alternativas](#alternativas-consideradas)).

## Arquitetura

MVC + DDD/Clean Architecture, com CQRS leve no mesmo banco. Os controllers só traduzem HTTP em mensagens; a Wolverine é o mediator em processo (`IMessageBus.InvokeAsync`) e envolve cada handler de comando numa transação do EF Core (`AutoApplyTransactions`). Os handlers de consulta (`GetAccount`, `ListAccounts`) são `[NonTransactional]`: uma leitura servida do cache não abre transação nem precisa do banco. Comandos passam pelo agregado `Account` e pelo `IAccountRepository`; consultas usam `IAccountQueries` (projeção `AsNoTracking`).

### Dependências entre projetos

```mermaid
flowchart BT
    Domain["KrtBank.Accounts.Domain<br/>agregado Account, VOs Cpf e HolderName,<br/>eventos de domínio, IAccountRepository"]
    Contracts["KrtBank.Accounts.Contracts<br/>eventos de integração v1 e topologia<br/>(sem dependências)"]
    Application["KrtBank.Accounts.Application<br/>handlers (POCOs), IAccountQueries,<br/>mapper domínio para integração"]
    Infrastructure["KrtBank.Accounts.Infrastructure<br/>EF Core/PostgreSQL, Wolverine Outbox + RabbitMQ,<br/>FusionCache"]
    ServiceDefaults["KrtBank.ServiceDefaults<br/>Serilog, OpenTelemetry, health checks"]
    Api["KrtBank.Accounts.Api<br/>controllers MVC, ProblemDetails, OpenAPI/Scalar"]
    Worker["KrtBank.Consumers.Sample<br/>worker: Prevenção a Fraude e Cartões"]

    Application --> Domain
    Application --> Contracts
    Infrastructure --> Application
    Api --> Application
    Api --> Infrastructure
    Api --> ServiceDefaults
    Worker --> Contracts
    Worker --> ServiceDefaults
```

As setas apontam para a dependência. O Domain não depende de nenhum outro projeto nem de framework; o Contracts também não, para poder virar um pacote compartilhado com as Áreas. Essas regras são verificadas por testes de arquitetura (NetArchTest, `tests/KrtBank.Accounts.UnitTests/Architecture/LayerDependencyTests.cs`).

| Projeto | Papel |
|---|---|
| `src/KrtBank.Accounts.Domain` | Agregado `Account` (Id Guid v7, sem setters públicos, `Version` incrementada a cada mudança efetiva), VOs `Cpf` e `HolderName`, eventos de domínio, `DomainException` com `Code` estável. |
| `src/KrtBank.Accounts.Application` | Comandos e consultas (`OpenAccount`, `ChangeHolderName`, `ActivateAccount`, `DeactivateAccount`, `RemoveAccount`, `GetAccount`, `ListAccounts`) e o `AccountIntegrationEventMapper`. |
| `src/KrtBank.Accounts.Contracts` | `AccountOpened`, `AccountChanged`, `AccountRemoved` e `AccountEventTopology` (nome lógico e exchange de cada evento). |
| `src/KrtBank.Accounts.Infrastructure` | `AccountsDbContext` (schema `accounts`), migrações, repositório, filtro global de Conta Removida, tradução de erros do banco, Outbox/RabbitMQ (`Messaging/`) e cache (`Caching/`). |
| `src/KrtBank.Accounts.Api` | `AccountsController`, `CodedExceptionHandler` (código de erro para status HTTP), `ETag`/`If-Match`. |
| `src/KrtBank.Consumers.Sample` | Worker com as Áreas de exemplo e o guard de idempotência `IProcessedEventStore`. |
| `src/KrtBank.ServiceDefaults` | `AddServiceDefaults()` e `MapDefaultEndpoints()`, usados pela API e pelo worker (segue a convenção de nome do Aspire sem depender dele). |

### Contrato HTTP

| Operação | Rota | Request | Resposta |
|---|---|---|---|
| Abrir | `POST /api/v1/accounts` | `{ holderName, cpf }` | 201 + `Location` + corpo + `ETag` |
| Ler | `GET /api/v1/accounts/{id}` | — | 200 + corpo + `ETag: "{version}"` |
| Listar | `GET /api/v1/accounts?page&pageSize&status&cpf` | — | 200 `{ items, page, pageSize, totalCount }` |
| Alterar nome | `PUT /api/v1/accounts/{id}` | `{ holderName }` | 204 + `ETag` |
| Ativar | `POST /api/v1/accounts/{id}/activate` | — | 204 + `ETag` |
| Desativar | `POST /api/v1/accounts/{id}/deactivate` | — | 204 + `ETag` |
| Remover | `DELETE /api/v1/accounts/{id}` | — | 204 |

- O corpo da Conta é `{ id, holderName, cpf, status, createdAt, updatedAt }`, com o CPF só com dígitos e o Status como `"Active"`/`"Inactive"`. A Conta nasce Ativa; o CPF aceita entrada com ou sem máscara e é imutável.
- A listagem é ordenada por `createdAt` desc (Id como desempate), com `pageSize` padrão 20 e máximo 100. Uma `page` além da última (até `int.MaxValue`) devolve `items` vazio com o `totalCount`. O filtro `cpf` devolve 0 ou 1 item.
- Uma Alteração que não muda nada (ativar uma Conta Ativa, repetir o mesmo nome) responde 204 com o mesmo `ETag` e não publica evento.
- A Remoção é lógica e irreversível: o registro fica com `removed_at` para auditoria, e a Conta passa a responder 404 em todas as rotas e some da listagem.

Erros seguem ProblemDetails (RFC 9457), sempre com `traceId` e, para erros de negócio, com `code`:

| Cenário | Status | `code` |
|---|---|---|
| CPF / nome do Titular inválido | 400 | `account.invalid_cpf` / `account.invalid_holder_name` |
| JSON malformado, campo ausente, `page`/`pageSize`/`status` fora do intervalo | 400 (`ValidationProblemDetails`) | — |
| Conta inexistente ou Removida | 404 | `account.not_found` |
| CPF já usado (inclusive por uma Conta Removida, sem revelar isso) | 409 | `account.cpf_already_registered` |
| Duas escritas concorrentes na mesma `Version` | 409 | `account.concurrency_conflict` |
| `If-Match` divergente da versão atual | 412 | `account.precondition_failed` |

### Fluxo de escrita

```mermaid
flowchart LR
    Client["Cliente HTTP"] --> Ctrl["AccountsController"]
    Ctrl -- "IMessageBus.InvokeAsync" --> Handler["Handler de comando<br/>(Application)"]
    Handler --> Agg["Account<br/>muda estado, Version++,<br/>registra evento de domínio"]
    Handler -- "mapper" --> IE["Evento de integração<br/>(cascading message)"]

    subgraph TX["Uma transação no PostgreSQL"]
        DB[("schema accounts<br/>tabela accounts")]
        OB[("schema wolverine<br/>Outbox")]
    end

    Agg --> DB
    IE --> OB

    OB -- "relay da Wolverine" --> EX{{"exchange fanout<br/>krtbank.accounts.account-*.v1"}}
    OB -- "só Changed e Removed" --> LQ["fila local durável<br/>account-cache-invalidation"]
    LQ --> Inv["AccountCacheInvalidationHandler<br/>RemoveAsync em L1 + L2 + backplane"]

    EX --> FQ["fraud-prevention.account-opened<br/>fraud-prevention.account-changed<br/>fraud-prevention.account-removed"]
    EX --> CQ["cards.account-opened"]
    FQ --> W["KrtBank.Consumers.Sample<br/>guard de idempotência e ordem"]
    CQ --> W
```

O estado da Conta e o evento entram no banco na mesma transação, então nenhum evento se perde se o processo cair entre o commit e a publicação: a Wolverine reenvia o que ficou no Outbox. Detalhes e opções descartadas em [ADR 0001](docs/adr/0001-wolverine-outbox-rabbitmq.md).

### Observabilidade

- `/health/live` não depende de nada; `/health/ready` verifica PostgreSQL, RabbitMQ e Redis. Só o PostgreSQL fora deixa a API `Unhealthy` (HTTP 503, a réplica sai do balanceador). RabbitMQ ou Redis fora deixam a API `Degraded` (HTTP 200, com `Degraded` no corpo): sem o Redis a leitura cai para o banco, e sem o RabbitMQ as escritas continuam (201/204) e os eventos esperam no Outbox até o broker voltar. Tirar a réplica do balanceador nesse caso transformaria um atraso na entrega em indisponibilidade.
- No worker de exemplo o RabbitMQ fora é `Unhealthy`: o broker é a única entrada dele, e sem ele o worker não faz nada. O worker não recebe tráfego nem expõe endpoint de health, então isso não tira nada do ar; e como a checagem é só de readiness, não reinicia o processo (o cliente do RabbitMQ reconecta sozinho). Cada host escolhe isso explicitamente em `AddServiceDefaults(messageBrokerFailureStatus: ...)`.
- Serilog com logs estruturados: texto em `Development`, JSON compacto no compose, sempre com TraceId/SpanId. Os logs também vão para o Aspire Dashboard via OTLP quando `OTEL_EXPORTER_OTLP_ENDPOINT` está definido.
- OpenTelemetry (traces e métricas) com ASP.NET Core, HttpClient, Npgsql, Wolverine e FusionCache. A Wolverine propaga o W3C Trace Context pelo envelope do Outbox e pelo RabbitMQ, então a requisição HTTP e o handler do worker aparecem no mesmo trace.

## Eventos

| Evento | Exchange fanout | Nome lógico | Quando |
|---|---|---|---|
| `AccountOpened` | `krtbank.accounts.account-opened.v1` | `account-opened.v1` | Abertura (`accountVersion` = 1) |
| `AccountChanged` | `krtbank.accounts.account-changed.v1` | `account-changed.v1` | Alteração efetiva; `change` = `HolderNameChanged` \| `Activated` \| `Deactivated` |
| `AccountRemoved` | `krtbank.accounts.account-removed.v1` | `account-removed.v1` | Remoção; traz `removedAt` |

Todo evento carrega metadados e o snapshot completo da Conta, para que a Área não precise consultar a API ao reagir. JSON com System.Text.Json, camelCase e enums como string:

```json
{
  "eventId": "019ad0c4-6f1e-7c3a-9b1e-2f0a8c7d5e41",
  "occurredAt": "2026-11-30T14:05:12.345678+00:00",
  "accountVersion": 3,
  "change": "Deactivated",
  "accountId": "019ad0c2-1b7a-7e55-8d0c-4a6f3e2b9c10",
  "holderName": "Maria da Silva Souza",
  "cpf": "52998224725",
  "status": "Inactive",
  "createdAt": "2026-11-30T14:01:03.120004+00:00",
  "updatedAt": "2026-11-30T14:05:12.345678+00:00"
}
```

- **`eventId`** (Guid v7): estável entre reentregas; é a chave de idempotência.
- **`accountVersion`**: a versão da Conta depois da mudança; serve para descartar eventos antigos que cheguem fora de ordem.
- **`occurredAt`**: quando o fato aconteceu no domínio, não quando foi publicado.
- **Garantia:** entrega at-least-once, possivelmente fora de ordem. Todo consumidor deve ser idempotente por `eventId` e descartar `accountVersion` menor ou igual ao último que já viu. A exceção é o `AccountOpened`: cada tipo de evento tem sua própria exchange, então não há ordem entre tipos, e a abertura pode chegar depois de uma alteração. Ela é um fato único (triagem, oferta de cartão) e nunca deve ser descartada como antiga, só como duplicada. Decisão completa: [ADR 0003](docs/adr/0003-ordem-dos-eventos-no-consumidor.md).
- **Topologia:** a API declara só os exchanges. Cada Área declara as próprias filas e as liga ao exchange (fanout), então uma Área nova não exige mudança na API. A identidade no fio vem de `AccountEventTopology` (`src/KrtBank.Accounts.Contracts`), não do nome da classe .NET.
- **Versionamento:** dentro da v1 só entram mudanças aditivas. Uma quebra vira um tipo v2 publicado num exchange novo, em paralelo, e cada Área migra no seu ritmo.

### Consumidores de exemplo (`KrtBank.Consumers.Sample`)

| Área | Fila | Eventos |
|---|---|---|
| Prevenção a Fraude | `fraud-prevention.account-opened`, `fraud-prevention.account-changed`, `fraud-prevention.account-removed` | os três |
| Cartões | `cards.account-opened` | só `AccountOpened` |

Os handlers só registram log estruturado. O guard `IProcessedEventStore` (em memória, por Área) envolve cada handler: descarta um `eventId` já visto e um `accountVersion` menor ou igual ao último visto para a Conta (exceto `AccountOpened`, que só é descartado se duplicado), sempre com log (`discarded duplicate ...` / `discarded stale ...`), e só registra o evento depois que o handler termina sem exceção. Mensagens que falham repetidamente seguem os defaults da Wolverine: retentativas e depois a fila de dead letter no RabbitMQ.

Uma ressalva: mensagens publicadas antes da primeira subida do worker se perdem, porque as filas das Áreas ainda não existem para receber do exchange. No compose isso não acontece na prática, porque o worker sobe junto com a API.

## Mapa do enunciado

| Item do enunciado | Onde aparece |
|---|---|
| **CRUD da Conta** (ID, nome do titular, CPF, Status Ativa/Inativa) | `AccountsController` (`src/KrtBank.Accounts.Api/Accounts/`) com as rotas da seção [Contrato HTTP](#contrato-http); comandos e consultas em `src/KrtBank.Accounts.Application/Accounts/`; agregado em `src/KrtBank.Accounts.Domain/Accounts/Account.cs`. O "U" virou intenções explícitas (`PUT` do nome, `activate`, `deactivate`) e o "D" é uma Remoção lógica. |
| **Notificar as áreas** quando a conta é criada, atualizada ou deletada | Eventos em `src/KrtBank.Accounts.Contracts/`, publicação via Outbox em `src/KrtBank.Accounts.Infrastructure/Messaging/AccountEventMessaging.cs`, Áreas de exemplo em `src/KrtBank.Consumers.Sample/Areas/`. Veja [Eventos](#eventos). |
| **Custo de consultas repetidas no mesmo dia** | `src/KrtBank.Accounts.Infrastructure/Caching/` e [ADR 0002](docs/adr/0002-fusioncache-invalidacao-via-outbox.md). Veja [Redução do custo de leitura](#redução-do-custo-de-leitura). |
| **Clean Code** | Nomes da linguagem do domínio (Conta, Titular, Abertura, Remoção) no código em inglês; handlers pequenos e sem estado; erros com códigos estáveis; `.editorconfig`, `Nullable` e `TreatWarningsAsErrors` em `Directory.Build.props`. |
| **SOLID** | Controllers só traduzem HTTP (S); `IAccountQueries` é estendida pelo decorator `CachedAccountQueries` sem mudar o handler (O, L); interfaces pequenas e separadas para escrita e leitura, `IAccountRepository` x `IAccountQueries` (I); `IAccountRepository` declarado no Domain e implementado na Infrastructure (D). |
| **MVC** | `[ApiController]` em `src/KrtBank.Accounts.Api/Accounts/AccountsController.cs`, com DTOs de request/response em `AccountContracts.cs` e `ListAccountsContracts.cs`. |
| **DDD** | Agregado `Account` com invariantes e eventos de domínio; VOs `Cpf` e `HolderName`; `DomainException` com `Code`; repositório por agregado; contratos de integração separados dos eventos de domínio. |
| **Testes unitários** | `tests/KrtBank.Accounts.UnitTests` (domínio, handlers, mapper, cache, guard do worker, arquitetura), além de `tests/KrtBank.Accounts.IntegrationTests`. Veja [Testes](#testes). |
| **Publicar o código no git** | Este repositório, com histórico em conventional commits, um PR por ticket e CI no GitHub Actions (`.github/workflows/ci.yml`). |
| **.NET 8** | Desvio deliberado para .NET 10; veja [Decisões e desvios](#decisões-e-desvios). |
| **Banco de dados da sua preferência** | PostgreSQL 17 (EF Core + Npgsql). |

## Testes

```bash
dotnet test --solution KrtBank.slnx
```

Os testes de integração sobem PostgreSQL, RabbitMQ e Redis via Testcontainers, então o Docker precisa estar rodando. O runner é o Microsoft.Testing.Platform (configurado em `global.json`), por isso o comando usa `--solution`. O CI (`.github/workflows/ci.yml`) roda build e todos os testes em `ubuntu-latest` a cada push em `main` ou `feat/**` e em todo pull request, e coleta cobertura (Coverlet) só como informação, sem gate.

Bibliotecas: xUnit v3, AwesomeAssertions, NSubstitute, NetArchTest, `WebApplicationFactory` e Testcontainers. Os nomes seguem `Method_GivenPrecondition_ThenResult`.

O que está coberto:

- **HTTP da API** (`tests/KrtBank.Accounts.IntegrationTests`, contra containers reais): Abertura com 201 e `AccountOpened` publicado no exchange (lido de uma fila real, em camelCase com enums como string); CPF inválido, campo ausente e JSON malformado (400); CPF duplicado e duas Aberturas simultâneas com o mesmo CPF (uma Conta e 409); listagem com filtros, paginação estável e parâmetros fora do intervalo (400); troca de nome, ativação e desativação com novo `ETag` e `AccountChanged`; operação sem mudança (mesmo `ETag`, nada publicado); `If-Match` divergente (412); conflito de `Version` com um escritor concorrente (409, determinístico via lock de linha); Remoção (204, `AccountRemoved`, depois 404, some da listagem e o CPF continua recusado com 409); cache servindo a cópia sem ir ao banco, inclusive com o banco inacessível, 404 não cacheado, invalidação depois de Alteração e de Remoção; queda do Redis durante uma Alteração seguida de restart da API (com Redis próprio, parado e religado com os dados): a remoção falha enquanto o Redis está fora e, depois do restart, a retentativa durável tira a versão antiga e a API passa a servir a nova; `/health/live` e `/health/ready`, incluindo o `/health/ready` com o RabbitMQ parado (200 `Degraded`) e depois também com o PostgreSQL parado (503 `Unhealthy`), num host com containers próprios.
- **Domínio** (unitários, sem mocks): `Cpf` (dígitos verificadores, máscara, dígitos repetidos), `HolderName`, e `Account` (Abertura, cada Alteração, Remoção, `DomainException` numa Conta Removida, nenhum evento numa operação sem mudança, o evento certo por método e o incremento de `Version`).
- **Application** (unitários, com `IAccountRepository` mockado): handlers de Abertura, Alteração e Remoção (eventos devolvidos como cascading messages, CPF duplicado, Conta não encontrada, `If-Match`) e o mapper domínio para integração.
- **Cache** (unitários): Redis fora cai para o banco; leituras simultâneas da mesma Conta fria carregam uma vez; Conta não encontrada não é cacheada; `Remove` força nova leitura; a verificação por versão remove só uma entrada mais antiga que o evento, e a invalidação agenda essa verificação; com o Redis fora, a remoção e o recheck falham (para serem retentados) em vez de confirmar.
- **Guard do worker** (unitários): duplicata descartada, versão antiga descartada, versão nova aceita, Áreas independentes, retentativa aceita depois de um handler que falhou.
- **Health checks** (unitários): o status de falha do RabbitMQ é o que o host escolhe (`Degraded` ou `Unhealthy`), o PostgreSQL continua `Unhealthy` e o Redis `Degraded`; com o broker inacessível, a readiness reporta exatamente esse status.
- **Arquitetura** (NetArchTest): Domain sem dependências; Application sem Infrastructure/Api/EF/ASP.NET; Infrastructure sem Api; Contracts sem dependências. Handlers de consulta são `[NonTransactional]` e handlers de comando nunca são (convenção verificada por reflexão e, na integração, pelo grafo de handlers da Wolverine).

Não há testes unitários de controllers, de configuração do EF, de logs ou de traces: esse comportamento é coberto pela fronteira HTTP.

## Decisões e desvios

### .NET 10 em vez de .NET 8

O enunciado pede **.NET 8**. Mesmo assim, este projeto usa **.NET 10 (LTS)**, e a escolha é deliberada:

- O suporte oficial do .NET 8 **terminou em 10/11/2026** ([política de suporte .NET](https://dotnet.microsoft.com/platform/support/policy/dotnet-core)). Começar hoje um projeto novo numa versão sem suporte significa nascer sem correções de segurança, o que é inaceitável num banco.
- O ecossistema já está removendo o alvo `net8.0`. Por exemplo, a Wolverine 6.x, usada aqui para Outbox e mensageria ([ADR 0001](docs/adr/0001-wolverine-outbox-rabbitmq.md)), só mira .NET 9/10.
- O .NET 10 é a LTS atual, e a migração a partir do .NET 8 é direta: nada do que o enunciado pede depende de algo específico do .NET 8.

### Wolverine em vez de MassTransit

O MassTransit seria a escolha "óbvia" para Outbox + RabbitMQ em .NET, mas a partir da v9 tem licença comercial, e a linha v8 (Apache-2.0) só recebe correções até o fim de 2026. A Wolverine 6.x (MIT) tem Outbox EF Core nativo, transporte RabbitMQ, e ainda faz o papel de mediator em processo, o que tira o MediatR da arquitetura. Detalhes em [ADR 0001](docs/adr/0001-wolverine-outbox-rabbitmq.md).

### FusionCache em vez de `HybridCache`

Backplane para manter o L1 coerente entre instâncias, fail-safe, jitter e proteção contra stampede. Detalhes em [ADR 0002](docs/adr/0002-fusioncache-invalidacao-via-outbox.md).

### AwesomeAssertions em vez de FluentAssertions

A FluentAssertions passou a ter licença comercial a partir da v8. A AwesomeAssertions é o fork MIT da linha anterior, com a mesma API (`.Should()...`), então a troca não muda a forma de escrever os testes.

### xUnit v3 no Microsoft.Testing.Platform

Os testes rodam no Microsoft.Testing.Platform (`"test": { "runner": "Microsoft.Testing.Platform" }` em `global.json`), não no VSTest. Na prática: `dotnet test --solution KrtBank.slnx`, e a cobertura vem do `coverlet.MTP` (`--coverlet`), não do `coverlet.collector`.

### LGPD: o CPF viaja nos eventos

O CPF é dado pessoal, e ele está no payload dos eventos porque Prevenção a Fraude precisa cruzá-lo com as próprias bases sem consultar a API. Isso é aceitável enquanto o broker for da rede interna do banco e só as Áreas autorizadas puderem ligar filas aos exchanges. Se o broker fosse compartilhado com terceiros ou com Áreas sem base legal para tratar o CPF, a alternativa seria tirá-lo do evento (a Área consultaria a API, com autorização) ou publicar um evento separado, restrito, para quem precisa dele.

### Outros desvios e escolhas encontrados na implementação

- **Paginação inválida responde 400, não é ajustada.** `page < 1`, `pageSize` fora de 1–100 ou um `status` desconhecido respondem 400 `ValidationProblemDetails`, em vez de serem trazidos silenciosamente para o limite. Um cliente que pede 500 itens fica sabendo que recebeu menos do que pediu.
- **Regra do nome do Titular.** Não estava fechada na spec. Ficou: espaços nas pontas removidos e espaços internos colapsados; de 2 a 150 caracteres; só letras (com acento), espaço, apóstrofo, hífen e ponto; pelo menos uma letra (`src/KrtBank.Accounts.Domain/Accounts/HolderName.cs`).
- **`If-Match` malformado responde 412.** Ausente ou `*` não restringe nada; um valor que não é um `ETag` válido, ou uma lista de vários, nunca casa com a versão atual e responde 412.
- **Sem instrumentação OpenTelemetry de EF Core e de StackExchange.Redis.** Os dois pacotes só existem em versão beta. Os spans do Npgsql já trazem cada SQL (o que cobre o EF Core), e os spans da FusionCache cobrem as operações no Redis (L2 e backplane). Não há `Meter` próprio: as métricas vêm de ASP.NET Core, HttpClient, runtime, Npgsql, Wolverine e FusionCache.
- **Só os eventos que invalidam o cache vão para a fila local.** A spec pede que cada evento também seja roteado para uma fila local durável, mas só `AccountChanged` e `AccountRemoved` vão para `account-cache-invalidation`: são os únicos que tornam uma entrada do cache obsoleta. `AccountOpened` não tem consumidor local (uma Conta recém-aberta ainda não está no cache), então uma rota para ele só criaria mensagens sem handler.
- **Sem durable inbox nos consumidores.** O inbox da Wolverine deduplica pelo id do envelope e exigiria um banco no worker; o guard em memória por `eventId`/`accountVersion` mostra a regra de negócio que cada Área precisa ter.
- **Na primeira subida com banco vazio**, o EF registra um `Error` "Failed executing DbCommand ... `__ef_migrations_history`" antes de aplicar as migrações. É inofensivo: é a verificação da tabela de histórico que ainda não existe.

## Alternativas consideradas

| Alternativa | Por que não |
|---|---|
| **Minimal APIs** | O enunciado pede MVC explicitamente. Com controllers finos que só traduzem HTTP em mensagens, a diferença de código é pequena. |
| **Application services chamados direto pelo controller** | Funcionaria, mas a Wolverine já é necessária para o Outbox. Usá-la também como mediator dá a transação do EF Core e o Outbox na mesma unidade de trabalho de graça, com handlers que são POCOs testáveis. |
| **`PUT {holderName, status}`** (atualização genérica) | Mistura duas intenções num endpoint e exige descobrir o que mudou comparando campos. Endpoints por intenção (`PUT` do nome, `activate`, `deactivate`) geram exatamente um evento com um `change` claro, e o CPF fica imutável por construção. |
| **Lock no Redis ou `SELECT ... FOR UPDATE`** | Concorrência otimista com a `Version` como concurrency token resolve o caso comum sem segurar locks. Duas escritas concorrentes nunca se sobrescrevem: a segunda recebe 409, e o cliente pode usar `If-Match` para detectar que trabalha com uma versão antiga (412). A unicidade do CPF fica no índice único do banco. |
| **Expiração absoluta à meia-noite** | Leitura literal de "mesmo dia", mas concentra todas as expirações em 00:00 e não acrescenta correção, que vem da invalidação. 24h + jitter custa o mesmo e espalha a carga ([ADR 0002](docs/adr/0002-fusioncache-invalidacao-via-outbox.md)). |
| **`HybridCache` nativo** | Sem backplane: manter o L1 coerente entre instâncias exigiria uma expiração local curta, o que devolve leituras ao banco. Também sem fail-safe e jitter. |
| **HTTP caching (`Cache-Control`/`ETag` + `If-None-Match`)** | Complementa, não substitui: depende de cada Área implementar cache do lado dela, e o custo do enunciado está no banco, que o cache do servidor já protege. A API já devolve `ETag`, então um `304 Not Modified` seria uma evolução natural. |
| **Logging padrão do .NET em JSON** (`AddJsonConsole`) | Resolve o formato, mas o Serilog dá configuração por `appsettings`, enrichers, request logging em uma linha por requisição e o sink OTLP para o Aspire Dashboard com o mesmo pipeline. |

## Em produção, eu faria

- **Migrações como bundle no pipeline** (`dotnet ef migrations bundle`), aplicadas por um passo de deploy com permissão de DDL, em vez de na subida da API. A flag `Database:ApplyMigrationsOnStartup` existe só para dev e para o compose.
- **`If-Match` obrigatório** nas Alterações, respondendo **428 Precondition Required** quando ausente, para que nenhum cliente sobrescreva uma versão que não viu.
- **`Idempotency-Key` no `POST` de Abertura**, para que uma retentativa do cliente depois de um timeout devolva a mesma resposta em vez de um 409.
- **Paginação por cursor** (keyset em `createdAt`/`id`) no lugar do offset, que fica lento e instável em tabelas grandes.
- **Política de retry com backoff exponencial** nos consumidores, ajustada por tipo de erro, antes da DLQ, além de alarmes sobre a DLQ.
- **Store do guard de idempotência no banco da própria Área**, gravado na mesma transação que o efeito do handler, no lugar do dicionário em memória.
- **`KrtBank.Accounts.Contracts` como pacote NuGet interno**, versionado com o contrato (v1, v2...), para que as Áreas consumam os tipos sem depender do repositório da API.
- **Probe de saúde no worker** (liveness/readiness do consumidor e do RabbitMQ) para o orquestrador reiniciá-lo quando travar.
- **AppHost do Aspire** para orquestrar o ambiente de desenvolvimento no lugar do compose, já que o `ServiceDefaults` segue a mesma convenção.
- **Autenticação e autorização** (OAuth 2.0/OIDC com JWT, escopos por operação; mTLS ou credenciais por Área no broker).
- **Deploy na AWS**: API e worker em ECS Fargate (ou EKS) atrás de um ALB; PostgreSQL no RDS/Aurora; Redis no ElastiCache; RabbitMQ no Amazon MQ; segredos no Secrets Manager; OpenTelemetry exportando para o CloudWatch/X-Ray (ou outro backend OTLP); CD a partir do mesmo pipeline do CI.
