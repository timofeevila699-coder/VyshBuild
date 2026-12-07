# ВышBuild

ВышBuild принимает студенческие работы в ZIP, сохраняет их и проверяет, есть ли в архиве файлы проекта C#. Преподаватель может получить сводку по номеру задания. Сервисы написаны на C# с ASP.NET Core Minimal API и .NET 10.

## Запуск

Из корня проекта с запущенным Docker выполни:

```bash
docker compose up --build -d
docker compose ps
```

Gateway доступен на `http://127.0.0.1:8088`. Store и Build Service общаются внутри сети Compose. ZIP и метаданные сохраняются в томе `store-uploads`, отчёты — в `build-reports`. Данные сохраняются при пересоздании контейнеров и после обычного `docker compose down`.

## Архитектура

| Компонент | Ответственность |
| --- | --- |
| Store Service | Проверяет поля формы, присваивает сдаче `submissionId`, хранит ZIP и метаданные. По запросу выдаёт архив или список сдач по заданию. |
| Build Service | Скачивает ZIP из Store, проверяет список записей в архиве, сохраняет и выдаёт отчёт. |
| Gateway | Принимает запросы клиента, вызывает сервисы по HTTP, собирает сводку и возвращает понятные ответы при сбоях. |

```mermaid
flowchart TD
    Client["Клиент"] --> Gateway["Gateway"]
    Gateway -->|Сохранить ZIP или получить список сдач| Store["Store Service"]
    Gateway -->|Запустить проверку или получить отчёт| Build["Build Service"]
    Build -->|Получить ZIP по ID сдачи| Store
```

При загрузке Gateway пересылает форму в Store. Store записывает архив и метаданные, а затем возвращает `submissionId`. Gateway передаёт этот ID в Build Service. Build скачивает ZIP у Store, проверяет его и сохраняет JSON-отчёт. Gateway ждёт результата и отдаёт отчёт в ответе на исходный запрос.

При запросе сводки Gateway получает из Store список сдач, затем запрашивает отчёт по каждому `submissionId`. Каждая запись ответа содержит `submission` с метаданными и `report` с результатом. Если Build вернул `404` для конкретного отчёта, в сводке будет `"report": null`. Для задания без сдач возвращается `[]`.

## API

| Сервис | Метод и маршрут | Результат |
| --- | --- | --- |
| Gateway | `POST /submissions` | Принимает форму и возвращает отчёт с ID сдачи. |
| Gateway | `GET /assignments/{assignmentId}/reports` | Возвращает список сдач и их отчётов. |
| Store | `POST /submissions` | Сохраняет архив и возвращает метаданные. |
| Store | `GET /submissions/{submissionId}/file` | Возвращает ZIP или `404`. |
| Store | `GET /assignments/{assignmentId}/submissions` | Возвращает метаданные сдач по заданию. |
| Build | `POST /builds/{submissionId}` | Запускает проверку и сохраняет отчёт. Тело запроса пустое. |
| Build | `GET /builds/{submissionId}` | Возвращает сохранённый отчёт или `404`. |

Форма загрузки передаётся как `multipart/form-data`: `studentName` — непустое имя, `assignmentID` — положительный целый номер, `file` — непустой файл.

### Как проверяется ZIP

Build открывает архив для чтения и проверяет имена его записей. `hasProject` становится `true`, если найден хотя бы один `.csproj`, а `hasSources` — если найден хотя бы один `.cs`. Расширения сравниваются без учёта регистра. `passed` равен `true`, когда есть оба типа файлов. Если ZIP не читается, отчёт содержит `passed: false` и сообщение об ошибке.

Эти условия выбраны для быстрой проверки двух признаков проекта C#. Сервис проверяет структуру ZIP. Компиляция и запуск кода в этой проверке отсутствуют. Отрицательный результат проверки возвращается с `200 OK`, потому что результат анализа получен и сохранён. Отчёт содержит `submissionId`, флаги, `message` и время проверки `checkedAt` в UTC.

## Сценарии для демонстрации

Создай два тестовых архива из корня проекта:

```bash
demo_dir=$(mktemp -d)
zip -j "$demo_dir/project.zip" StoreService/StoreService.csproj StoreService/Program.cs
zip -j "$demo_dir/source-only.zip" StoreService/Program.cs
```

Импортируй [VyshBuild.postman_collection.json](VyshBuild.postman_collection.json) в Postman. В папке **Gateway — Docker Compose** открой нужный запрос и выбери архив в **Body → form-data → file**. Для успешного сценария выбери `project.zip`, для отрицательного — `source-only.zip`. Postman покажет результаты проверок ответа. Адрес Gateway и номер задания заданы переменными коллекции. [Документация Postman по загрузке файла](https://learning.postman.com/docs/use/send-requests/create-requests/parameters#form-data)

Те же два маршрута можно проверить без Postman:

```bash
curl -i http://127.0.0.1:8088/submissions \
  -F "studentName=Demo Student" \
  -F "assignmentID=3" \
  -F "file=@$demo_dir/project.zip"

curl -i http://127.0.0.1:8088/assignments/3/reports
```

Для просмотра внутренних API подними Store и Build напрямую в разных терминалах из корня проекта:

```bash
dotnet run --project StoreService --launch-profile http
dotnet run --project BuildService --launch-profile http
```

Команды запускают локальные экземпляры на портах `5214` и `5254`. В папке Postman **Внутренние API — локальный запуск** сначала сохрани сдачу в Store. Запрос запишет её ID в переменную коллекции `localSubmissionId`. Затем по этому ID можно скачать ZIP, запустить проверку и получить сохранённый отчёт. Для сводки в этой папке есть отдельный запрос к списку сдач Store.

## Что происходит при сбое

| Ситуация | Ответ Gateway |
| --- | --- |
| Поля загрузки отсутствуют или заполнены неверно | `400` с пояснением. |
| Store недоступен или не ответил вовремя при загрузке | `503` или `504`. Gateway сообщает, что сохранение подтвердить не удалось. |
| ZIP сохранён, но Build недоступен, не ответил вовремя или вернул HTTP-ошибку | `503`, `504` или `502` соответственно. Ответ содержит `submissionId` и сообщение о сохранённой работе. |
| При сборе сводки сервис недоступен, не отвечает вовремя или возвращает неожиданный статус | `503`, `504` или `502` соответственно. |

Таймаут вызова Store из Gateway — 30 секунд, Build — 10 секунд. Для демонстрации сбоя Build выполни `docker compose stop build`, повтори загрузку и проверь, что ответ `503` содержит ID сдачи. Затем выполни `docker compose start build` и запроси сводку. Сохранённая сдача появится в ней с `"report": null`. Для демонстрации сбоя Store можно повторить проверку с `docker compose stop store` и затем вернуть его через `docker compose start store`.

## Использование ИИ

Автор писал и отлаживал сервисы на C# и собирал их через Docker Compose. ИИ объяснял устройство HTTP и ASP.NET Core, предлагал фрагменты кода и шаги для диагностики, помогал проверять сценарии, подготовил README и Postman-коллекцию.
