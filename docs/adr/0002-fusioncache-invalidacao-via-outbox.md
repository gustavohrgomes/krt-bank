# FusionCache com invalidação via Outbox; o TTL é só rede de segurança

A leitura de uma Conta por ID passa por um cache em duas camadas: L1 em memória e L2 no Redis (ElastiCache em produção), com backplane Redis entre as instâncias. A biblioteca é a **FusionCache (MIT)**, e não o `HybridCache` nativo do .NET. A FusionCache tem backplane para manter o L1 coerente entre instâncias, *fail-safe*, jitter de expiração e proteção contra *cache stampede*, recursos que o `HybridCache` não oferece ou só oferece parcialmente.

A correção do cache **não depende do TTL**. Quando uma Conta é alterada ou removida, o handler local da Wolverine consome o próprio evento pela fila durável do Outbox e chama `RemoveAsync` na chave. A invalidação herda a garantia at-least-once da publicação ([ADR 0001](0001-wolverine-outbox-rabbitmq.md)). Por isso o TTL serve só para limitar memória e como rede de segurança. Ele é de **24h com jitter de até 2h**, e não "até a meia-noite": o custo é o mesmo (uma leitura por Conta por dia) e as expirações não se concentram em 00:00.

## Considered Options

- **`HybridCache` (nativo)**: sem dependência externa, mas sem backplane. A coerência do L1 entre instâncias exigiria uma expiração local curta.
- **Redis puro (`IDistributedCache`)**: simples, mas sem L1 e sem proteção contra stampede.
- **Expiração absoluta à meia-noite (America/Sao_Paulo)**: leitura literal de "mesmo dia", mas concentra todas as expirações num instante e não acrescenta correção, que já vem da invalidação.
- **Evict direto no handler após o commit**: defasagem mínima, mas uma falha do Redis naquele instante deixa a entrada obsoleta até o TTL.

## Consequences

- Há uma janela de milissegundos entre o commit e a remoção da entrada, na qual uma leitura pode devolver a versão anterior.
- Uma leitura fria que carregou a versão anterior antes do commit pode gravá-la de volta depois do `Remove`. Para fechar essa corrida, cada invalidação agenda na mesma fila durável uma segunda verificação (`RecheckAccountCache`, 5 s depois) que remove a entrada se a versão em cache ainda for menor que o `accountVersion` do evento. Uma cópia obsoleta dura, no pior caso, cerca de 5 s, e não 24h.
- O fail-safe fica ligado (janela de ~2h): com o banco fora, uma entrada vencida por TTL é servida. A invalidação usa sempre `Remove` (nunca `Expire`), para que uma Conta alterada ou removida nunca volte pelo fail-safe.
- Falha do Redis é *fail-open* na leitura: ela cai para o banco e gera um log de aviso.
- Na invalidação, falha do Redis é *estrita*: a remoção (e o recheck) relança a exceção do L2/backplane em vez de deixá-la na fila de *auto-recovery* da FusionCache, que é só em memória e se perde num restart. A fila durável tenta de novo com backoff (primeiro em memória, depois agendado na caixa de entrada durável, a cada 1 min sem limite) e nunca manda para a dead letter por causa do Redis. Uma mensagem confirmada significa que o Redis não tem mais a cópia obsoleta.
- Fora do escopo: cache negativo (404 não é cacheado), cache da listagem, eager refresh e soft/hard timeouts. O HTTP caching (`Cache-Control`/`ETag`) nas Áreas consumidoras fica só como menção no README.
