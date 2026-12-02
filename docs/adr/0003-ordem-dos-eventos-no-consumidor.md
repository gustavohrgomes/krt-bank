# Uma exchange por tipo de evento; a ordem entre tipos é tratada no consumidor

Cada evento de Conta tem sua própria exchange fanout (`account-opened.v1`, `account-changed.v1`, `account-removed.v1`), e cada Área liga uma fila própria a cada exchange que lhe interessa ([ADR 0001](0001-wolverine-outbox-rabbitmq.md)). Por isso o RabbitMQ **não garante ordem entre tipos**: uma Conta aberta e renomeada logo em seguida pode ter o `AccountChanged` (v2) entregue antes do `AccountOpened` (v1). Isso acontece em operação normal, sem queda do broker. Nos testes exploratórios, 1 de 7 aberturas seguidas de alteração rápida chegou depois da alteração, e a regra "descartar `accountVersion` menor ou igual ao último visto" fazia a triagem antifraude dessa Conta nunca rodar.

Mantemos a topologia e tratamos a ordem **no consumidor**. O guard de idempotência (`IProcessedEventStore`) segue descartando por `eventId` (duplicado) e por `accountVersion` (antigo), com uma exceção: o `AccountOpened` **nunca é descartado como antigo**, só como duplicado. A abertura é um fato único (triagem, oferta de cartão), e não um retrato do estado que uma versão mais nova substitui. A última versão vista nunca regride: uma abertura atrasada não faz uma alteração antiga voltar a ser aceita.

## Considered Options

- **Garantir a ordem por Conta na publicação** (uma única exchange e uma fila por Área para todos os eventos de Conta, ou exchange *consistent hash* por `accountId` com consumidor único por partição): resolve na origem, mas muda a topologia e o contrato com todas as Áreas, troca o roteamento por tipo por um *dispatch* dentro do consumidor e limita o paralelismo por fila. E nem assim dispensa a tolerância a desordem: retentativas, dead letter e reprocessamento continuam podendo reordenar as mensagens.
- **Esperar o `AccountOpened` antes de processar alterações** (guardar ou devolver à fila a alteração de uma Conta ainda não vista): preserva a ordem do ponto de vista da Área, mas exige estado durável de pendências e um *timeout* para Contas cujo evento de abertura se perdeu ou foi para a dead letter.
- **Descartar só por `eventId`, sem verificar versão**: simples, mas uma alteração antiga entregue depois de uma nova sobrescreveria o estado mais recente nas Áreas que mantêm cópia da Conta.

## Consequences

- A triagem antifraude e a oferta de cartão rodam para toda Conta aberta, mesmo quando a abertura chega depois de uma alteração ou remoção.
- Uma Área pode receber o `AccountOpened` depois de já ter processado o `AccountRemoved` da mesma Conta. O `AccountOpened` carrega o estado da abertura (sempre `Active`, v1), então só a Área que também consome `AccountRemoved` sabe que a Conta já saiu, e cabe a ela decidir o que fazer. A Área de Cartões do sample só consome `AccountOpened` e pode oferecer cartão a uma Conta já removida: é aceito para o sample, mas uma Área real que age sobre a Conta deve consumir também a remoção ou consultar a API.
- Entre alterações e remoções vale a regra de versão: um `AccountChanged` ou `AccountRemoved` com `accountVersion` menor ou igual ao último visto é descartado, porque o evento mais novo já carrega o estado completo da Conta.
- A regra faz parte do contrato documentado no README (garantia de entrega) e vale para qualquer consumidor novo, não só para o `KrtBank.Consumers.Sample`.
- Se no futuro surgir um evento que dependa de ordem estrita entre tipos, a decisão deve ser revista em favor de ordem por Conta na publicação.
