# ВышBuild — учебный CI-лайт (КПО ДЗ №3)

Микросервисная система с синхронным HTTP-взаимодействием для приёма домашних работ, эвристической проверки «на сборку» и сводки для преподавателя.

## 1. Архитектура и разделение ответственности

```mermaid
flowchart LR
    Client["Postman / ConsoleClient"] --> GW["API Gateway (:5000)"]
    GW -->|"1. POST /api/artifacts"| Store["File Storing Service (:5001)"]
    GW -->|"2. POST /api/reports/analyze"| Analyze["File Analysis Service (:5002)"]
    Analyze -->|"3. GET /api/artifacts/{id}/content"| Store
    Store --- V1[("store-data")]
    Analyze --- V2[("analysis-data")]
```

* **File Storing Service** — сохраняет загруженные файлы на диск и хранит реестр сдач (`submissions.json`) в своём volume. Не знает про анализ и отчёты.
* **File Analysis Service** — запрашивает файл у Store, прогоняет эвристическую проверку, сохраняет `BuildReport` в свой `reports.json`, отдаёт аналитику по заданию и HTML-карточку билда.
* **API Gateway** — единая точка входа: оркестрирует `Store → Analyze`, маршрутизирует запросы отчётов и обрабатывает недоступность бизнес-сервисов.

## 2. Сценарий сдачи (End-to-End)

1. Клиент отправляет `POST /api/submissions` (`studentName`, `assignmentId`, `file`) в **API Gateway**.
2. **Gateway** синхронно вызывает **File Storing Service** (`POST /api/artifacts`) — файл сохраняется, вычисляется номер попытки, возвращается `SubmissionRecord`.
3. **Gateway** синхронно вызывает **File Analysis Service** (`POST /api/reports/analyze`).
4. **Analysis** скачивает байты файла из **Store** (`GET /api/artifacts/{artifactId}/content`), проверяет проект и сохраняет `BuildReport`.
5. **Gateway** возвращает `201 Created` с данными сдачи, отчётом и ссылкой `reportCardUrl` на визуальную HTML-карточку.
6. Преподаватель запрашивает сводку: `GET /assignments/{assignmentId}/reports`.

## 3. Обработка падения сервисов

* **Упал `FileStoringService`:** Gateway возвращает `503 Service Unavailable` (или `504` при таймауте) с JSON `ApiErrorResponse`; `GET /health` возвращает `503 Degraded`.
* **Упал `FileAnalysisService`:** файл уже сохранён в Store, а Gateway возвращает `503` с `submissionId` и подсказкой повторить анализ после восстановления сервиса через `POST /api/submissions/{submissionId}/analyze`.

Проверка в Docker:
```bash
docker compose stop file-analysis
# POST /api/submissions -> 503 с сохранённым submissionId
docker compose start file-analysis
# POST /api/submissions/{submissionId}/analyze -> 201 с отчётом
```

## 4. Алгоритм эвристической проверки

`BuildHeuristicAnalyzer` выполняет 3 последовательные проверки и пишет лог сборки:
1. **Размер файла:** строго больше 0 байт (пустые файлы получают `Red`).
2. **Формат и исходники:** валидный `.zip` (внутри должен быть хотя бы один файл кода — архив из одного `README` получает `Red`) либо поддерживаемый исходник (`.cs`, `.py`, `.cpp`, `.c`, `.java`, `.js`, `.ts`, `.go`, `.rs`).
3. **Точка входа / базовый синтаксис:** для ZIP — наличие проектного файла (`.csproj`, `.sln`, `CMakeLists.txt`, `Makefile`, `package.json`, `Dockerfile` и др.) или точки входа (`Program.cs`, `main.*`); для одиночного файла — отсутствие маркеров merge-конфликта (`<<<<<<<`).

Все проверки пройдены → **`Green`**, иначе **`Red`**.

## 5. Запуск и тестирование

```bash
# Поднять микросервисы в Docker
docker compose up --build

# Запустить консольный клиент (пункт 5 — демо-сценарий ТЗ)
dotnet run --project src/VyshBuild.ConsoleClient

# Сборка и юнит-тесты
dotnet build VyshBuild.sln
dotnet test tests/VyshBuild.Tests/VyshBuild.Tests.csproj --no-build
```

* Коллекция Postman: `postman/VyshBuild.postman_collection.json`.
* Визуализация билда: `http://localhost:5000/api/reports/{reportId}/card` (и цветной вывод в консольном клиенте).

## 6. Роль ИИ

ИИ использовался для красивого README и комментариев в коде, а также для Dockerfile-конфигураций, коллекции Postman и юнит-тестов.
