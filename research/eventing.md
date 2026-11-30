# Pesquisa: mecanismo de eventos e garantia de entrega

> Ticket: [#4](https://github.com/gustavohrgomes/krt-bank/issues/4) · Data: 2026-11-30 · Escopo: teste técnico .NET 8, entrega em ~1 dia, infra local via docker-compose.

## Pergunta

Como avisar várias **Áreas consumidoras** (Prevenção a Fraude, Cartões, ...) quando uma **Conta** é aberta, alterada ou removida (remoção lógica)? Que broker usar (SNS+SQS/LocalStack, RabbitMQ ou Kafka) e como garantir a entrega: publicar direto após o commit ou usar Transactional Outbox?

## Recomendação

**RabbitMQ + Transactional Outbox, com MassTransit 8.5.x (Apache-2.0) e o EF Core Outbox no banco relacional (PostgreSQL ou SQL Server).**

- Cada evento (`ContaAberta`, `ContaAlterada`, `ContaRemovida`) é publicado num exchange *fanout* durável. Cada Área consumidora tem a sua fila, ligada a esse exchange. É exatamente a topologia padrão do MassTransit no RabbitMQ.
- O evento é gravado na tabela de outbox **na mesma transação** que a Conta. Um serviço em background entrega depois ao broker. Isso garante entrega *at-least-once* sem *dual write*.
- Os consumidores precisam ser idempotentes (deduplicar por `MessageId`/`EventId`). O MassTransit oferece o *consumer inbox* para isso.
- O docker-compose fica com 2 containers (DB + `rabbitmq:4-management`), sem conta nem token. O avaliador roda com `docker compose up`.

**Ressalva de licença (importante):** a partir da v9 o MassTransit é comercial ("MassTransit is a commercial product that must be licensed", [NuGet MassTransit](https://www.nuget.org/packages/MassTransit)). A v8 segue Apache-2.0: a 8.5.12 saiu em 21/10/2026 e tem alvo `net8.0`. Pelo [anúncio da v9](https://masstransit.io/introduction/v9-announcement), a v8 recebe patches só **até o fim de 2026**. Para um teste isso é aceitável, mas a escolha deve ser registrada num ADR, citando as alternativas MIT abaixo como caminho de saída.

## Comparativo de brokers

| Critério | RabbitMQ (fanout) | SNS+SQS via LocalStack | Kafka |
|---|---|---|---|
| Fan-out para N áreas | Nativo: exchange fanout, 1 fila por área | Nativo: tópico SNS, 1 fila SQS por área | Via consumer groups (1 group por área) |
| Setup local | 1 container, sem credenciais | **Exige `LOCALSTACK_AUTH_TOKEN` (conta) desde a 2026.03**, ou fixar a imagem ≤ 4.14 sem updates | 1 container KRaft (`apache/kafka`); mais tuning (tópicos, partições) |
| Cliente .NET 8 | `RabbitMQ.Client` 7.x; MassTransit/Wolverine/CAP | `AWSSDK.SimpleNotificationService`/`SQS` 4.x; `AWS.Messaging` 1.6 (net8); MassTransit/Wolverine/CAP | `Confluent.Kafka` 2.x; MassTransit Rider/Wolverine/CAP |
| Outbox pronto | Sim (via MassTransit/Wolverine/CAP) | Sim (via MassTransit/Wolverine/CAP) | Sim (via libs); o `Confluent.Kafka` puro não tem |
| Aderência à AWS (o enunciado cita AWS) | Média (Amazon MQ for RabbitMQ existe) | **Alta** | Média (MSK) |
| Adequação a 1 dia | **Alta** | Média (atrito do token para quem avalia) | Baixa (overkill para 3 eventos de CRUD) |

Notas:
- **LocalStack**: desde março de 2026 a imagem é única (`localstack/localstack`) e exige auth token. O plano gratuito é só para uso não comercial. Fixar uma versão antiga funciona sem token, mas fica sem patches ([blog LocalStack, "The road ahead"](https://blog.localstack.cloud/the-road-ahead-for-localstack/), [Docker images](https://docs.localstack.cloud/references/docker-images/), [Auth token](https://docs.localstack.cloud/getting-started/auth-token/)). Isso pesa contra: quem avalia teria de criar conta ou rodar uma imagem congelada.
- **Kafka**: dá retenção e replay, mas não há requisito para isso. Adiciona conceitos (partição, chave, offset) sem ganho no escopo.
- **SNS+SQS** só ganha se o banco escolhido for DynamoDB (ver abaixo) ou se a narrativa "nativo AWS" for prioridade.

## Garantia de entrega: publish após commit vs Outbox

- **Publish direto após `SaveChanges`**: é simples, mas é um *dual write*. Se o processo cair ou o broker estiver fora entre o commit e o publish, o evento se perde e Cartões/Fraude nunca sabem da Conta. Publicar antes do commit tem o problema inverso (evento de Conta que não existe). Num banco, isso não é aceitável como resposta "sênior".
- **Transactional Outbox**: o evento vai para a tabela `OutboxMessage` na mesma transação da Conta. Um *delivery service* publica e marca como entregue. O resultado é *at-least-once*, com a ordem preservada por outbox (o MassTransit usa `ConcurrentDeliveryLimit = 1` por padrão). O custo é de 3 tabelas na migration e algumas linhas de configuração ([MassTransit – Transactional Outbox](https://masstransit.massient.com/documentation/configuration/middleware/outbox)).
- **Consequência**: os consumidores devem ser idempotentes. O contrato do evento deve levar `EventId`, `OccurredAt`, `AccountId` e um snapshot/versão da Conta.

## Bibliotecas .NET 8 (verificado no NuGet em 2026-11-30)

| Lib | Versão p/ net8 | Licença | Outbox | Transportes | Observação |
|---|---|---|---|---|---|
| MassTransit | 8.5.12 (out/2026) | Apache-2.0 | EF Core (Postgres, SQL Server, MySQL...), MongoDB. **Sem DynamoDB** | RabbitMQ, SQS/SNS, Kafka (Rider), in-memory | v9.x é comercial; v8 com patches até fim de 2026. `MassTransit.EntityFrameworkCore` 8.5.12 em net8 puxa EF Core ≥ 9.0.1. Test harness in-memory muito bom |
| Wolverine (`WolverineFx`) | **5.41.1** (nov/2026) | MIT | EF Core (Postgres, SQL Server testados), Marten etc. | RabbitMQ, SQS/SNS, Kafka | **A 6.x (mai/2026+) só tem alvo net9/net10**, então em net8 fica-se preso na 5.x. Usa um modelo próprio de handlers ([docs EF Core](https://wolverinefx.net/guide/durability/efcore/)) |
| DotNetCore.CAP | 10.0.2 (ago/2026) | MIT | É o núcleo da lib (SQL Server, Postgres, MySQL, MongoDB) | RabbitMQ, Kafka, SNS+SQS, etc. | Suporta net8 na versão atual. API baseada em `[CapSubscribe]`; SNS/SQS com `SNSServiceUrl`/`SQSServiceUrl` p/ LocalStack ([docs CAP SQS](https://cap.dotnetcore.xyz/user-guide/en/transport/aws-sqs/)) |
| Paramore.Brighter | 10.8.2 | MIT | Sim (vários stores) | RabbitMQ, SQS/SNS, Kafka | Mais cerimônia (Command Processor) |
| AWS.Messaging | 1.6.0 (net8) | Apache-2.0 | **Não** | SQS, SNS, EventBridge | Apenas publish/subscribe |
| RabbitMQ.Client / Confluent.Kafka | 7.3.0 / 2.16.0 | Apache-2.0 / Apache-2.0 | Não | o próprio broker | Outbox feito à mão (tabela + `BackgroundService`, ~150 linhas) |

Licenças conferidas via GitHub API (repos `JasperFx/wolverine` MIT, `dotnetcore/CAP` MIT, `BrighterCommand/Brighter` MIT, `MassTransit/MassTransit` Apache-2.0 na linha v8) e pelo `licenseExpression` dos pacotes no NuGet.

Contexto: o suporte oficial do .NET 8 (LTS) terminou em 10/11/2026 ([política de suporte .NET](https://dotnet.microsoft.com/platform/support/policy/dotnet-core)), e as libs estão começando a remover o alvo `net8.0` (caso da Wolverine 6). Vale citar isso no README como risco conhecido, já que o enunciado exige .NET 8.

## Como a escolha do banco muda a conclusão

- **PostgreSQL ou SQL Server**: a recomendação vale como está. O outbox EF Core é suportado por MassTransit, Wolverine e CAP. Sem diferença relevante entre os dois para este tema.
- **DynamoDB**: **muda a conclusão**. Nenhuma das libs acima (MassTransit, Wolverine) oferece outbox em DynamoDB. O caminho idiomático é gravar a Conta e o item de evento com `TransactWriteItems` (ou usar o próprio item da Conta) e ler o **DynamoDB Streams** (CDC) para publicar em SNS → SQS por área ([DynamoDB Streams](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/Streams.html), [TransactWriteItems](https://docs.aws.amazon.com/amazondynamodb/latest/APIReference/API_TransactWriteItems.html)). Isso puxa LocalStack (com o problema do token), um poller de stream feito à mão e muito mais esforço: não cabe com folga em 1 dia.
- **MongoDB** (não listado): o MassTransit tem outbox MongoDB, mas exige replica set no compose.

## Testabilidade

- **Unitário**: o domínio levanta domain events (`ContaAberta`...). O mapeamento domínio → evento de integração é testável sem broker.
- **Integração**: `AddMassTransitTestHarness()` (in-memory) verifica que o evento foi publicado (`harness.Published.Any<ContaAberta>()`). Com Testcontainers (`Testcontainers.PostgreSql`/`MsSql`, `Testcontainers.RabbitMq`) dá para testar outbox + broker reais. O módulo LocalStack do Testcontainers herda o problema do token.
- **Cenário-chave a testar**: o commit da Conta grava a linha na outbox, e um rollback não gera evento.

## Alternativas (em ordem)

1. **RabbitMQ + outbox com Wolverine 5.x ou CAP (MIT)**: evita o tema de licença do MassTransit. O CAP é o mais simples para "outbox + fan-out". A Wolverine é mais moderna, mas fica presa na 5.x em net8.
2. **RabbitMQ + outbox feito à mão** (tabela `OutboxMessages` no mesmo `DbContext` + `BackgroundService` com `RabbitMQ.Client` 7): zero dependência comercial e mostra domínio do padrão. Custa mais código e testes (retry, lock entre instâncias, ordering).
3. **SNS+SQS (LocalStack fixado em 4.14 ou com token) + outbox via MassTransit/CAP**: melhor narrativa AWS, com atrito de setup para o avaliador.
4. **Kafka**: só se houver requisito de replay/retenção, o que não é o caso.

## Pontos de atenção para a implementação

- No MassTransit, a fila de uma Área só é ligada ao exchange quando o endpoint sobe pela primeira vez. Mensagens publicadas antes disso são descartadas ([docs RabbitMQ transport](https://masstransit.massient.com/documentation/transports/rabbitmq)). No compose, subir os consumidores-exemplo (Fraude, Cartões) junto ou declarar a topologia.
- `ContaRemovida` é remoção lógica: o evento sai do mesmo fluxo outbox de um update.
- Versionar o contrato (`krt.onboarding.conta-aberta.v1` ou namespace estável) para não acoplar consumidores ao tipo .NET.

## Fontes

- MassTransit v9 announcement: https://masstransit.io/introduction/v9-announcement
- MassTransit no NuGet (v9 comercial; 8.5.12 Apache-2.0): https://www.nuget.org/packages/MassTransit , https://www.nuget.org/packages/MassTransit/8.5.12
- MassTransit Transactional Outbox: https://masstransit.massient.com/documentation/configuration/middleware/outbox
- MassTransit RabbitMQ transport/topologia: https://masstransit.massient.com/documentation/transports/rabbitmq
- Wolverine EF Core outbox: https://wolverinefx.net/guide/durability/efcore/ · NuGet: https://www.nuget.org/packages/WolverineFx
- CAP (SNS/SQS): https://cap.dotnetcore.xyz/user-guide/en/transport/aws-sqs/ · NuGet: https://www.nuget.org/packages/DotNetCore.CAP
- AWS.Messaging: https://github.com/awslabs/aws-dotnet-messaging
- LocalStack, mudanças de 2026: https://blog.localstack.cloud/the-road-ahead-for-localstack/ · https://docs.localstack.cloud/references/docker-images/ · https://docs.localstack.cloud/getting-started/auth-token/
- DynamoDB Streams: https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/Streams.html
- Política de suporte .NET: https://dotnet.microsoft.com/platform/support/policy/dotnet-core
