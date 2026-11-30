# Wolverine (não MassTransit) para Outbox e publicação no RabbitMQ

Os eventos de Conta são publicados em exchanges fanout do RabbitMQ por meio de um Transactional Outbox, gravado na mesma transação do PostgreSQL. Escolhemos a **Wolverine 6.x (MIT)** em vez do MassTransit, a escolha "óbvia" do ecossistema .NET: a partir da v9 o MassTransit passou a ter licença comercial, e a linha v8 (Apache-2.0) só recebe correções até o fim de 2026. A Wolverine tem outbox EF Core nativo, transporte RabbitMQ e inbox para consumidores idempotentes, e a série 6.x mira .NET 9/10, o que combina com a adoção do .NET 10.

## Considered Options

- **MassTransit 8.x**: maduro e conhecido, mas fixar uma linha que perde suporte no fim de 2026 seria herdar dívida desde o primeiro dia.
- **CAP 10 (MIT)**: o mais simples para "outbox + fan-out", mas com modelo de programação menos alinhado a handlers/DDD.
- **Outbox feito à mão** (tabela + BackgroundService + RabbitMQ.Client): controle total, mas é custo de implementação que não diferencia a solução.

## Consequences

- A Wolverine também atua como mediator e message bus em processo, o que tira o MediatR da arquitetura (ver ticket de Arquitetura da solução).
- A entrega é at-least-once: os consumidores devem ser idempotentes.
- Pesquisa de origem: branch `research/mecanismo-de-eventos`, arquivo `research/eventing.md`.
