# KRT Bank: API de Contas

API de Onboarding para gerenciar as Contas dos clientes do banco KRT (teste técnico).

> Este README ainda está em construção; as seções abaixo registram decisões já tomadas.

## Versão do .NET: por que .NET 10 e não .NET 8

O enunciado do exercício pede **.NET 8**. Mesmo assim, este projeto usa **.NET 10 (LTS)**, e a escolha é deliberada:

- O suporte oficial do .NET 8 **terminou em 10/11/2026** ([política de suporte .NET](https://dotnet.microsoft.com/platform/support/policy/dotnet-core)). Começar hoje um projeto novo numa versão sem suporte significa nascer sem correções de segurança, o que é inaceitável num banco.
- O ecossistema já está removendo o alvo `net8.0`. Por exemplo, a Wolverine 6.x, usada aqui para Outbox e mensageria ([ADR 0001](docs/adr/0001-wolverine-outbox-rabbitmq.md)), só mira .NET 9/10.
- O .NET 10 é a LTS atual, e a migração a partir do .NET 8 é direta: nada do que o enunciado pede depende de algo específico do .NET 8.
