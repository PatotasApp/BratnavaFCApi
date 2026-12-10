# Auditoria de notificações do PatotasApp

Referência: API da main em 10/12/2026 (commit base `5ba9b3a`), mais as correções locais desta alteração. Foi feita leitura dos serviços, jobs, endpoints administrativos e do roteador do app disponível na referência local `origin/main`. Não foram consultados logs ou configurações efetivas de produção, nem feitas entregas reais a aparelhos.

**Situação**: “Existente” significa que há código de envio; não comprova que o push foi recebido. “Correção local” indica o envio que era iniciado sem aguardar e foi ajustado nesta alteração; enquanto não publicada, a versão existente em produção continua sujeita ao problema. Jobs dependem de agendamento, configuração e execução do ambiente. Firebase depende de token ativo, permissões e entrega pelo dispositivo.

O serviço de push tenta registrar mensagens no sininho antes do envio; uma conta sem token ativo pode ter a mensagem no sininho, mas não recebe push. A gravação do sininho pode falhar, e não há garantia transacional ou fila de repetição para todas as notificações. Para `SendToGroupAsync`, o código de produção seleciona jogadores vinculados à conta e não convidados; casos que usam envio direto ou listas têm regras próprias.

## Patota e membros

| Situação que dispara | Quem recebe | Situação / tipo |
|---|---|---|
| Convite para entrar na patota | Usuário convidado | Existente — `group_invite` |
| Convite da patota aceito | Administradores da patota | Correção local — `invite_accepted` |
| Jogador sai da patota | Administradores da patota | Existente — `player_left` |
| Administrador remove jogador | Administradores da patota | Existente — `player_removed` |
| Jogador é removido | Usuário removido, se vinculado | Correção local — `player_removed_self` |
| Usuário é promovido a administrador da patota | Usuário promovido | Existente — `promoted_admin` |
| Usuário é promovido a financeiro | Usuário promovido | Existente — `promoted_financeiro` |

## Partidas

| Situação que dispara | Quem recebe | Situação / tipo |
|---|---|---|
| Convite para partida ao abrir presença | Destinatários elegíveis da patota | Existente — `match_invite`, mensagem de dados com ações no app |
| Novos participantes adicionados na sincronização da partida | Usuários vinculados aos jogadores adicionados que passem pelo filtro de elegibilidade | Correção local — `match_invite` |
| Lembrete de presença | Jogadores com conta que ainda não responderam; regra e horários conforme agendamento | Existente — `match_invite_reminder` (24 h e 2 h) |
| Presença confirmada ou recusada | Administradores da patota, exceto o administrador que realizou a ação | Correção local — `attendance_confirmed` / `attendance_rejected` |
| Entrada na lista de espera | Jogador com conta e administradores, exceto o administrador que realizou a ação | Correção local — `match_waiting_list` |
| Promoção automática da lista de espera | Jogador com conta e administradores, exceto o administrador que realizou a ação que abriu a vaga | Correção local — `match_waiting_promoted` |
| Partida próxima sem o mínimo de confirmados | Administradores da patota | Existente e condicionado ao job — `match_no_quorum` |
| Partida iniciada ou encerrada para votação | Usuários dos participantes confirmados | Existente — `match_started` / `match_ended` |
| Times definidos | Usuários dos participantes confirmados | Correção local — `teams_assigned`; inclui o uniforme do destinatário quando a cor estiver definida, com mensagem genérica caso contrário |
| Lembrete de votação de MVP | Participantes elegíveis que ainda não votaram | Existente e condicionado ao job — `mvp_voting_reminder` |
| MVP definido | Usuários dos participantes confirmados | Correção local — `match_mvp` |
| Partida finalizada | Usuários dos participantes confirmados | Existente — `match_finalized` |

## Vagas e convidados externos

Esses fluxos dependem da disponibilidade da funcionalidade/feature flag no ambiente.

| Situação que dispara | Quem recebe | Situação / tipo |
|---|---|---|
| Jogador se candidata a uma vaga | Administradores da patota | Existente — `match_application` |
| Candidatura aprovada ou convite enviado pelo administrador | Jogador externo | Existente — `match_application_invite` |
| Candidatura recusada pelo administrador | Jogador externo | Existente — `match_application_rejected` |
| Jogador externo recusa convite | Administradores da patota | Existente — `match_application_declined` |
| Vaga/partida encerrada com candidaturas pendentes | Candidatos afetados | Existente — `match_application_closed` |

## Votações, eventos e temporadas

| Situação que dispara | Quem recebe | Situação / tipo |
|---|---|---|
| Votação comum ou votação de evento criada | Membros elegíveis da patota | Existente — `poll_created` |
| Votação encerrada manual ou automaticamente | Membros elegíveis da patota | Existente — `poll_closed` |
| Lembrete antes do encerramento da votação | Jogadores elegíveis sem resposta definitiva; em eventos, “Talvez” continua pendente | Existente e condicionado ao job — `poll_reminder` |
| Prazo de votação alterado para um prazo definido | Membros elegíveis da patota | Correção local — `poll_deadline_changed` |
| Evento criado diretamente ou confirmado por votação | Membros elegíveis da patota | Existente — `event_created` |
| Evento excluído | Membros elegíveis da patota | Existente — `event_deleted` |
| Lembrete de evento | Membros elegíveis da patota | Existente e condicionado ao job — `event_reminder` (24 h e 2 h) |
| Aniversário de jogador cadastrado | Membros elegíveis da patota | Job `birthday` existe, mas o registro recorrente é removido na inicialização; sem outro agendamento identificado, não é enviado automaticamente |
| Temporada encerrada e títulos selados | Membros elegíveis da patota | Existente — `season_closed` |

## Financeiro e plano da patota

| Situação que dispara | Quem recebe | Situação / tipo |
|---|---|---|
| Mensalidade ou cobrança extra marcada como paga | Financeiros da patota | Existente — `payment_confirmed` |
| Nova cobrança extra ou pagamento alterado de pago para pendente | Jogador vinculado à cobrança | Existente — `payment_pending` |
| Lembrete de mensalidade | Membros com conta e mensalidade pendente, conforme dia de vencimento configurado | `monthly_payment_reminder`: implementação presente, mas o agendamento roda apenas nos dias 10 e 20, enquanto o job espera rodar no dia 1 e no vencimento. Portanto não envia no dia 1 e só alcança vencimentos dia 10 ou 20, salvo execução externa adicional |
| Desconto aplicado em lote | Usuários vinculados aos jogadores afetados | Correção local — `extra_charge_discount` |
| Cobrança extra totalmente quitada | Financeiros da patota | Existente — `charge_fully_paid` |
| Plano ou teste próximo do vencimento | Administradores e financeiros | Existente e condicionado às configurações/job — `billing_reminder`; dias configuráveis |

## Operação da plataforma

| Situação que dispara | Quem recebe | Situação / tipo |
|---|---|---|
| Planilha passa a “em andamento” ou “finalizada” | Quem enviou a planilha | Existente — `group_spreadsheet` |
| Denúncia registrada | Administradores da patota quando aplicável e usuários de plataforma selecionados pelo serviço | Existente — `content_report` |
| Mensagem manual do painel para uma pessoa ou patota | Usuário ou membros elegíveis da patota selecionada | Existente — `admin_notification` |
| Mensagem manual global | Usuários com status ativo | Existente — `admin_broadcast` |

O app contém rotas para `password_changed`, `quorum_reached` e `championship_invite`, mas não foi localizado emissor correspondente na API da main auditada. A existência de uma rota não significa que o aviso seja enviado. A API da develop tem alterações posteriores para elegibilidade de convidados; não assuma que as regras da main e develop sejam idênticas.

## Avisos novos implementados localmente

Ainda não publicados: recusa e cancelamento de convite da patota; remoção de funções; alteração e cancelamento de partida futura; alteração de evento; resolução de denúncia; convite, inclusão de jogador, alteração, times, início, término dos jogos e cancelamento de campeonato; atribuição de lead a outra pessoa; e lembrete ao responsável após três dias sem atualização, limitado a um aviso por lead e responsável a cada sete dias. O lembrete depende do job recorrente do ambiente. O autor da alteração de presença não recebe os próprios avisos de presença/fila; os demais administradores e o jogador afetado continuam elegíveis.

As novas rotas para abrir o contexto específico foram incluídas no app local e dependem de uma nova versão instalada. A versão atual continua podendo mostrar o texto do aviso, mas pode abrir o início em vez do conteúdo exato. Os avisos de CRM levam ao início do app; o gerenciamento do lead continua no site administrativo.

## Oportunidades identificadas na auditoria original

As linhas de convite recusado/cancelado, alteração de partida/evento, campeonato, remoção de função, denúncia resolvida e CRM foram implementadas localmente após a auditoria. As demais são recomendações ainda não implementadas. A prioridade é uma sugestão de produto e deve considerar frequência, privacidade e preferências do usuário:

| Prioridade | Evento | Destinatário proposto | Evidência e cuidado |
|---|---|---|---|
| Alta | Convite para patota recusado | Administradores ou quem convidou | `GroupService.RejectInviteAsync` altera status sem emitir push; evitar interpretações constrangedoras e oferecer configuração. |
| Alta | Alteração de data, horário ou local de uma partida ainda futura | Participantes afetados | Revisar campos alterados e evitar disparo em ajustes sem impacto; incluir dados antigos e novos. |
| Alta | Evento de calendário alterado | Participantes/membros elegíveis | `CalendarService.UpdateEventAsync` atualiza e reprograma lembretes sem aviso equivalente a criação/exclusão. |
| Alta | Cadastro de convidado ou abertura de presença de campeonato e mudanças essenciais | Participantes envolvidos | Não foi encontrado envio de push no `ChampionshipService`; validar os fluxos de convite, início e alterações antes de projetar cada evento. |
| Média | Cancelamento de convite para patota | Pessoa cujo convite foi cancelado | `CancelInviteAsync` remove o convite sem aviso; útil para evitar que ela procure um convite que sumiu. |
| Média | Remoção de permissão de administrador ou financeiro | Pessoa que perdeu a função | Promoções têm aviso, mas `RemoveAdminAsync` e `RemoveFinanceiroAsync` não emitem aviso correspondente. |
| Média | Convite pendente há tempo demais | Pessoa convidada; resumo opcional ao administrador | Não foi identificado lembrete para convite de patota; limitar frequência e evitar duplicidade. |
| Média | Cobrança extra cancelada ou modificada significativamente | Jogadores afetados | Existe aviso para criação e desconto, mas é preciso conferir as transições de cancelamento/valor e políticas antes de implementar. |
| Média | Prazo de votação removido ou votação reaberta | Membros que precisam agir | O aviso atual de prazo é condicionado à existência de prazo; reabertura não emite aviso identificado. |
| Média | Tarefas do CRM atribuídas ou lead sem acompanhamento | Responsável pelo lead | Não foi localizado envio no fluxo de CRM; precisa definir prazos, canal e regras para não gerar ruído. |
| Média | Status de denúncia alterado ou resolvido | Autor da denúncia, com informação limitada | Hoje o aviso é para moderação na abertura; não foi identificado aviso ao autor na resolução. |
| Baixa | Vaga de partida esgotada ou nova vaga aberta | Interessados que escolherem acompanhar | Evitar broadcast para toda a base; requer opt-in e deduplicação. |

## Riscos transversais

- Além do aceite de convite da patota, foram identificadas 12 chamadas que iniciavam notificações sem aguardar: nove em partidas, uma em descontos, uma em alteração de prazo de votação e uma na remoção de jogador. A correção local as aguarda; confirmações e falhas de notificação continuam tratadas separadamente da operação principal nos caminhos ajustados.
- Outros fluxos já aguardam o envio, mas alguns fazem isso depois de salvar a operação e não isolam exceções. Nesses casos pode haver resposta de erro mesmo quando a alteração já foi salva; é necessária revisão específica antes de padronizar.
- O código não prova a entrega em aparelhos: consultar logs do Firebase, tokens, permissões e job scheduler para verificar um caso real.
- O job diário de aniversário não é registrado: a inicialização remove `birthday-daily`. O agendamento da mensalidade roda apenas nos dias 10 e 20, incompatível com as datas verificadas pelo próprio job. Esses agendamentos ainda não foram alterados nesta revisão.
- O push é melhor esforço e algumas falhas são apenas registradas em log. Uma fila persistente com retentativas e deduplicação é a solução mais robusta para avisos críticos; apenas aguardar a chamada não garante entrega.
- Em produção, `MatchReminderJob` exclui convidados mesmo que tenham conta. A develop tem uma alteração posterior para elegibilidade, que precisa ser considerada na integração.
- O roteador do app na referência local `origin/main` reconhece os tipos principais, inclusive fila de espera e candidaturas. Confirmar a versão instalada dos usuários antes de concluir o comportamento de navegação.
