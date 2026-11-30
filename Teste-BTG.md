# 🧪 Teste Técnico - Desenvolvedor Backend
 
## 📌 Objetivo
 
Você trabalha no time de Onboarding do banco KRT e precisa criar uma API que gerencie as contas dos clientes. Nesta api, o usuário precisa ser capaz de realizar um CRUD da conta de um cliente.
 
Os dados da conta devem ser:
 
- ID, Nome do titular, CPF e Status da conta (Ativa/ Inativa)

## 🛠️ Requisitos Técnicos
 
Por ser um banco, existem diversas áreas de tecnologia que precisam saber que uma conta foi **criada, atualizada ou deletada**, para que apliquem as regras de negócio pertinentes a ela. Por exemplo, a área de prevenção a fraude precisa saber que uma conta foi criada para quando o cliente realizar transações, ele não seja barrado. A área de cartões precisa saber que uma conta foi criada, para fornecer um cartão de crédito ao cliente.
 
O banco também tem uma preocupação com custos, e após a solução apresentada acima ter sido entregue em produção, você identificou que áreas do banco estão consultando os dados das mesmas contas diversas vezes ao dia. Como a AWS cobra por consulta ao banco de dados, como que você faria para evitar ter este custo desnecessário de consultas para uma conta que já foi consultada naquele mesmo dia?
 
## 🔧 Tecnologias Esperadas
 
- Linguagem: .Net 8
- Banco de dados da sua preferência
- Clean Code
- SOLID
- MVC
- Publicar o Código no git
- DDD
- Testes unitários