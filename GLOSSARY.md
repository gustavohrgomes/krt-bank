# Onboarding de Contas (KRT Bank)

Contexto responsável pelo ciclo de vida das contas de clientes do banco KRT, e por avisar as demais áreas do banco quando esse ciclo muda.

## Linguagem

**Conta**:
O vínculo de um cliente com o banco, identificado por um ID, pertencente a um único Titular.
_Avoid_: Cadastro, cliente, usuário

**Titular**:
A pessoa física dona de uma Conta, identificada por nome e CPF.
_Avoid_: Cliente, usuário, dono

**CPF**:
O documento que identifica o Titular; único entre Contas e imutável depois da abertura.
_Avoid_: Documento, CPF/CNPJ

**Status da Conta**:
A condição operacional de uma Conta: **Ativa** ou **Inativa**. Uma Conta Inativa continua existindo e pode voltar a ser Ativa.
_Avoid_: Situação, estado

**Conta Removida**:
Uma Conta que foi excluída do cadastro: deixa de ser visível, mas seu registro é preservado. Remoção não é um Status, e uma Conta Removida não volta.
_Avoid_: Conta deletada, conta encerrada, conta inativa

**Abertura**:
O início de uma Conta para um Titular; toda Conta nasce Ativa.
_Avoid_: Criação, cadastro

**Alteração**:
Uma mudança numa Conta existente e não Removida: troca do nome do Titular ou do Status. Uma tentativa que não muda nada não é uma Alteração.
_Avoid_: Atualização, edição

**Remoção**:
O ato que torna uma Conta uma Conta Removida.
_Avoid_: Exclusão, deleção, encerramento

## Áreas consumidoras

**Área consumidora**:
Uma área do banco (ex.: Prevenção a Fraude, Cartões) que reage à abertura, alteração ou remoção de uma Conta aplicando suas próprias regras.
_Avoid_: Assinante, cliente da API
