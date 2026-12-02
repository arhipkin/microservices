# TODO: декомпозиция Identity Platform MVP

**Статус:** 20 утверждённых задач опубликованы в GitHub Issues репозитория
`arhipkin/microservices`. Реализация не начата.

## Проверка публикации

- Все 20 Issues созданы и открыты.
- Нативные зависимости `Blocked by` проверены: 28 связей, циклов нет.
- Родительского Issue у спецификации нет, поэтому sub-issues не создавались.
- Исполнители и milestones не назначены.
- Ссылки на спецификацию и ADR сохранены в каждой задаче.
- **Метки не применились:** GitHub вернул `403 Resource not accessible by
  personal access token`. Все задачи пока без меток.

Планируемая разметка:

- `needs-info`: #4, #6, #10, #11, #13, #14, #15, #16, #19.
- `ready-for-agent`: остальные задачи.

Для завершения разметки нужен токен с правом назначать метки в этом
репозитории.

## Issues

| Issue | Название | Blocked by |
|---|---|---|
| [#3](https://github.com/arhipkin/microservices/issues/3) | Публичный HTTP-вход через Gateway | — |
| [#4](https://github.com/arhipkin/microservices/issues/4) | Регистрация и получение ссылки в тестовом почтовом ящике | — |
| [#5](https://github.com/arhipkin/microservices/issues/5) | Подтверждение email по ссылке | #4 |
| [#6](https://github.com/arhipkin/microservices/issues/6) | Повторный запрос письма подтверждения | #5 |
| [#7](https://github.com/arhipkin/microservices/issues/7) | Первый OIDC-вход и доступ к UserInfo | #5 |
| [#8](https://github.com/arhipkin/microservices/issues/8) | Повторный OIDC-вход и истечение браузерной сессии Identity | #7 |
| [#9](https://github.com/arhipkin/microservices/issues/9) | Временное ограничение неуспешных попыток входа | #7 |
| [#10](https://github.com/arhipkin/microservices/issues/10) | Явный выход из одной браузерной сессии Identity | #7 |
| [#11](https://github.com/arhipkin/microservices/issues/11) | Отзыв сессии при отказах Redis и БД | #10 |
| [#12](https://github.com/arhipkin/microservices/issues/12) | Назначение первого администратора | #5 |
| [#13](https://github.com/arhipkin/microservices/issues/13) | Диагностика учётной записи через внутренний Admin API | #8, #12 |
| [#14](https://github.com/arhipkin/microservices/issues/14) | Блокировка и разблокировка учётной записи | #13 |
| [#15](https://github.com/arhipkin/microservices/issues/15) | Корреляция HTTP-запроса между Gateway и Identity | #3, #4 |
| [#16](https://github.com/arhipkin/microservices/issues/16) | Независимые IP-лимиты Gateway | #3 |
| [#17](https://github.com/arhipkin/microservices/issues/17) | Публикация запросов из Outbox в Kafka | #4 |
| [#18](https://github.com/arhipkin/microservices/issues/18) | Проверки состояния Identity | #4 |
| [#19](https://github.com/arhipkin/microservices/issues/19) | Воспроизводимая локальная приёмка Gateway и Identity | #6, #9, #11, #14, #15, #16, #18 |
| [#20](https://github.com/arhipkin/microservices/issues/20) | Отдельный шаг миграции PostgreSQL перед запуском Identity | #4 |
| [#21](https://github.com/arhipkin/microservices/issues/21) | Ротация Data Protection без потери действующих cookie и ссылок | #7, #20 |
| [#22](https://github.com/arhipkin/microservices/issues/22) | Ротация сертификатов OpenIddict без потери действующих кодов и токенов | #7, #20 |

## Порядок выполнения

Граф допускает следующие параллельные волны. Задачу можно брать после
закрытия её собственных блокеров и согласования открытых уточнений; ждать
завершения всей волны не нужно.

1. **#3, #4**
2. **#5, #15, #16, #17, #18, #20**
3. **#6, #7, #12**
4. **#8, #9, #10, #21, #22**
5. **#11, #13**
6. **#14**
7. **#19**

Kafka-публикация **#17** и production-ветка **#20–#22** не блокируют локальную
сквозную приёмку **#19**.

## Источники

- [Спецификация Identity Platform MVP](docs/specifications/identity-platform-mvp.md)
- [Карта границ и приёмки](docs/architecture/mvp-boundaries-and-acceptance.md)
- [Журнал согласованных решений](docs/architecture/identity-mvp-decisions.md)
- [ADR-0001–0009](docs/adr/)
