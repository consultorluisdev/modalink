# Tarefas — ModaLink

> Atualizado em 17/12/2026. Retomar daqui.
> **Plano detalhado/handoff:** `/home/luislopes/.opencode/plan/PLANO_FINALIZACAO_MODALINK.md`

## Decisões arquiteturais (16/12/2026)
- **ModaLink:** finalizar agora como **single-tenant (uma loja)**; multi-tenancy não entra neste projeto.
- **Próximos sistemas:** todos serão **multi-tenant desde o início** (isolamento por tenant obrigatório desde o dia 1).
- **Registro público:** fechado — somente `Administrador` cria usuários.
- **Catálogo público:** `/loja-online` com carrinho + pedido via WhatsApp (sem gateway).

## Concluído em 17/12/2026

### Backend (P0)
- **Registro/RBAC:** `POST /auth/register` agora exige `Administrador`; escritas com roles:
  - Produtos Create/Update `Administrador,Vendedor`; Delete `Administrador`.
  - Clientes Create/Update `Administrador,Vendedor`.
  - Financeiro Pay `Administrador,Vendedor`; Unpay `Administrador`.
  - Configurações da loja Update `Administrador`.
- **Rate limiting** `auth` (10 req/min por IP) em login e registro (`Program.cs` + `[EnableRateLimiting("auth")]`).
- **JWT:** usa `Jwt:ExpirationHours` (default 2h) em vez de 7 dias; login com mensagem genérica; validação de role no `CreateUser`.
- **IsActive por request:** `OnTokenValidated` consulta `Users.IsActive`; token de usuário inativo/inexistente é rejeitado.
- **DTOs com DataAnnotations:** `ProductCreateDto`, `CreateCustomerDto` (movido para `DTOs/`), `ChangePasswordDto`, `PayInstallmentDto`, novo `StoreSettingDto` (não usa mais entidade direto).
- **Upload de imagem:** valida extensão (jpg/jpeg/png/webp), content-type e tamanho máximo 5 MB.
- **Financeiro:**
  - `GetReceivable`, `GetSummary` e `GetCustomerBalance` filtram pedidos `Cancelled`.
  - `PayInstallment`/`UnpayInstallment` bloqueiam pedido cancelado e usam `OrderStatusService.RecalculateAsync` (que agora considera `IsPaid` ou `PaidAmount >= Amount`).
  - Idempotência via header `Idempotency-Key` (reutiliza pagamento existente; não duplica).
  - `GetPaidAmount` corrigido (soma pagamentos não estornados com `Math.Min`).
  - Saldo de clientes (`CustomersController`) desconta pagamento parcial (`PaidAmount`).
- **Banco:** migration `20261217155730_AddUniqueEmailsAndIndexes` (unique `Users.Email`; unique parcial `Customers.Email`; índices `Orders.CreatedAt`, `Orders.Status`, `Installments.DueDate`, `Installments.IsPaid`). `dotnet-ef` local atualizado para 10.0.0.
- **Testes:** `dotnet test` → **89 aprovados** (incluindo novos: pedido cancelado, idempotência, filtro de cancelados).

### Frontend
- `AuthContext`: valida expiração do JWT ao carregar e a cada 30s (logout automático).
- `Financeiro.tsx`: `isItemOverdue`/`formatDate` sem bug de fuso horário.
- `SideBar.tsx`: item **Catálogo** (`/catalogo`) no menu; Configurações escondida para não-Administrador.
- Rotas: `/register` redireciona para `/login`; link “Registre-se” removido do login.
- `npm run build` passou (após corrigir permissão de `node_modules`).

### Ambiente
- Proxy Vite/CORS corrigidos em 16/12 (frontend Docker → `http://api:8080`; `api.ts` usa `/api`).
- Acesso na loja via Wi-Fi: `http://192.168.0.114:5173` (ou `luis-lopes.local:5173`).
- `LojaOnline` (`/loja-online`) já faz catálogo público + carrinho + checkout WhatsApp; precisa do **telefone da loja** em Configurações → Loja.

## Ainda falta (P1 / deploy)
- **Deploy público do catálogo** para compartilhar link com clientes:
  - API + PostgreSQL em produção (Render/Railway/VPS); envs `Jwt__*`, `ConnectionStrings__DefaultConnection`/`DATABASE_URL`, `Cors__AllowedOrigins__0=<domínio do frontend>`.
  - Frontend build estático (Vercel/Netlify) com `VITE_API_URL=https://<api>` (ou proxy `/api`).
  - HTTPS e CORS com domínio público.
  - Upload de imagens em storage persistente/cloud (hoje `wwwroot/uploads` some em redeploy).
  - Link final: `https://<domínio>/loja-online`.
- **Backend P1 (opcional):**
  - Relatórios/Dashboard usam `Order.Total` (ignoram juros `TotalWithInterest`) — definir regra contábil.
  - Agregações em memória/paginação: `OrdersController.GetStats`, `FinancesController`, `ProductsController.Get`, `OrdersController.Get`.
  - `StoreSetting` sem constraint de singleton.
  - HTTPS/`RequireHttpsMetadata` em produção.
  - Cliente identificado por nome exato no PDV; `CreditLimit` não validado.
  - Status legado `Completed` no banco.
  - Upload em storage persistente.
- **Dados/operacional:**
  - `admin@admin.com` estava como `Vendedor`; ajustar para `Administrador` se necessário:
    ```sql
    UPDATE "Users" SET "Role" = 'Administrador' WHERE "Email" = 'admin@admin.com';
    ```
  - Fixar IP do PC no roteador (reserva DHCP) para o link Wi-Fi não mudar.
  - Se o Wi-Fi da loja for compartilhado com clientes, considerar rede separada/visitantes (registro já fechado).

## Comandos
```bash
# backend
dotnet build backend/ModaLink.Api/ModaLink.Api.csproj
dotnet test backend/ModaLink.Tests/ModaLink.Tests.csproj

# frontend
cd frontend/modalink-frontend && npm run build

# docker dev
cd docker && docker compose --env-file ../.env up -d --build api frontend
docker logs modalink_api --tail=100
```
