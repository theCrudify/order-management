# Order Management API

REST API untuk mengelola order, stok, dan status pengiriman, dibuat untuk technical test .NET Developer
PT Adaya Solusi Teknologi. Fokusnya adalah empat hal yang dikeluhkan klien di soal: order ganda, stok minus,
status yang tidak konsisten antar admin, dan error yang sulit dilacak.

**Stack:** .NET 10 (ASP.NET Core Minimal API), EF Core 10 + Npgsql, PostgreSQL (Neon), FluentValidation,
Serilog, xUnit v3. Sebagai pelengkap ada UI Blazor WebAssembly yang di-host oleh API yang sama di `/app`.

**Demo:** https://order-management-flax-one.vercel.app (UI di `/app`, Swagger di `/swagger`; lihat [Deploy](#deploy)).

![Halaman detail order](docs/img/order-detail.png)

## Daftar isi

1. [Masalah klien dan solusinya](#1-masalah-klien-dan-solusinya)
2. [Requirement soal: di mana kodenya, apa buktinya](#2-requirement-soal-di-mana-kodenya-apa-buktinya)
3. [Cara menjalankan](#3-cara-menjalankan)
4. [Daftar endpoint](#4-daftar-endpoint)
5. [Pilihan database dan alasannya](#5-pilihan-database-dan-alasannya)
6. [Idempotency: strategi dan justifikasi](#6-idempotency-strategi-dan-justifikasi)
7. [Concurrency: Skenario A, B, C](#7-concurrency-skenario-a-b-c)
8. [Race condition lain](#8-race-condition-lain)
9. [Error handling](#9-error-handling)
10. [Logging dan tracing](#10-logging-dan-tracing)
11. [Testing](#11-testing)
12. [Arsitektur](#12-arsitektur)
13. [Di luar soal: login, RBAC, UI, performa](#13-di-luar-soal)
14. [Trade-off dan keterbatasan](#14-trade-off-dan-keterbatasan)
15. [Future work](#15-future-work)
16. [Deploy dan konfigurasi](#deploy)

## 1. Masalah klien dan solusinya

| Masalah di soal | Solusi | Bukti |
|---|---|---|
| Double order karena user klik Submit berulang | Header `Idempotency-Key`: key di-klaim dengan `INSERT` ber-primary-key di transaksi yang sama dengan order, retry mendapat respons pertama | `IdempotencyEndpointsTests`, `IdempotencyConcurrencyTests`, E2E `Problem1_ClickingSubmitFiveTimes_CreatesOneOrder` |
| Stok menjadi minus | Stok hanya berubah lewat satu `UPDATE` bersyarat yang atomik, ditambah `CHECK (stock_quantity >= 0)` | `StockConcurrencyTests`, `MigrationTests.Check_RejectsNegativeStock*` |
| Status tidak konsisten antar admin | Optimistic concurrency dengan kolom `version`; yang kalah mendapat `409` berisi status terbaru dan siapa yang mengubah | `StatusConcurrencyTests`, E2E `Problem3_ScenarioB_*` |
| Sulit melakukan tracing error | Correlation ID di setiap respons, setiap error, dan setiap baris log terstruktur | `CorrelationIdTests`, E2E `Problem4_*` |
| Aturan status tidak ditegakkan | Tabel transisi di domain, diuji untuk seluruh 25 kombinasi | `OrderStatusTransitionsTests`, `SoalContractTests.UpdateStatus_FollowsTheTransitionTable` |

## 2. Requirement soal: di mana kodenya, apa buktinya

| Requirement soal | Kode | Test |
|---|---|---|
| Create Order (`customerId`, `items`, `shippingAddress`) | `src/Api/Endpoints/OrderEndpoints.cs`, `src/Modules/Orders/Application/OrderService.cs` | `SoalContractTests.CreateOrder_WithTheBodyOfTheBrief_Returns201` |
| Get Order by ID | sama | `SoalContractTests.GetOrder_ById_Returns200_AndUnknownIdReturns404` |
| List Orders: filter status, customerId, date range, pagination | `src/Modules/Orders/Infrastructure/OrderRepository.cs` | `SoalContractTests.ListOrders_WithStatusCustomerDateRangeAndPaging_Returns200`, `OrderEndpointsTests.List_*` |
| Update Status dengan transisi valid; Delivered/Cancelled terminal | `src/Modules/Orders/Domain/OrderStatusTransitions.cs` | `OrderStatusTransitionsTests`, `SoalContractTests.UpdateStatus_FollowsTheTransitionTable` |
| Cancel hanya Pending/Confirmed, stok kembali | `OrderService.ChangeStatusWithinTransactionAsync` | `SoalContractTests.CancelOrder_WithoutABody_Returns200_AndTheStockComesBack` |
| Tabel Products: Id, Name, StockQuantity, Price | `src/Database/Migrations`, `database/schema.sql` | `MigrationTests.Products_HasColumnRequiredByTheBrief` |
| Stok berkurang saat order; ditolak bila kurang; tidak pernah minus | `src/Modules/Products/Infrastructure/StockLedger.cs` | `OrderEndpointsTests.Create_InsufficientStock_Is422_AndNoStockMovesAtAll`, `StockConcurrencyTests` |
| NFR 1 Idempotency | `src/Common/Application/Idempotency/IdempotentExecutor.cs` | `IdempotencyEndpointsTests`, `IdempotencyConcurrencyTests` |
| NFR 2 Skenario A, B, C | bagian 7 | `StockConcurrencyTests.ScenarioA_*`, `StatusConcurrencyTests.ScenarioB_*`, `IdempotencyConcurrencyTests.ScenarioC_*` |
| NFR 3 minimal 2 race condition lain | bagian 8 (13 kasus) | `OtherRaceConditionTests` dan lainnya |
| NFR 4 Error konsisten | `src/Api/ErrorHandling/` | `ErrorFormatTests.EveryError_HasTheSameShape` |
| NFR 5 Logging + correlation ID | `src/Api/Middleware/CorrelationIdMiddleware.cs` | `CorrelationIdTests` |
| NFR 6 Database relasional + migration | EF Core migrations + `database/schema.sql` | `MigrationTests` |
| NFR 7 Test, minimal satu test concurrent | `tests/` | 33 test `Category=Concurrency` dari 719 test; bisa juga dijalankan dari browser di `/app/lab` |

## 3. Cara menjalankan

### Mencoba demo tanpa memasang apa pun

| Yang dibuka | Alamat |
|---|---|
| UI | https://order-management-flax-one.vercel.app/app |
| Lab pengujian | https://order-management-flax-one.vercel.app/app/lab |
| Swagger UI | https://order-management-flax-one.vercel.app/swagger |
| Health check | https://order-management-flax-one.vercel.app/health/ready |

Login memakai akun demo pada tabel di bawah. Password-nya dikirim terpisah bersama link repo ini, karena tidak ada
password yang disimpan di repo. Request pertama setelah demo lama tidak dipakai bisa memakan 5–15 detik.

Alur yang bisa dicoba di UI: login sebagai `customer1@demo.local` → **Buat order** → pilih produk → kirim (stok
produk berkurang). Login sebagai `admin1@demo.local` → buka order itu → **Konfirmasi**, lalu **Batalkan** (stok
kembali). Riwayat status terlihat di halaman detail, dan setiap pesan error membawa correlation ID.

### Lab pengujian: semua kasus soal dari satu halaman

Halaman `/app/lab` menjalankan kasus-kasus soal terhadap API yang sebenarnya, tanpa harus login satu per satu:

1. **Akun.** Isi password akun demo sekali, klik **Login dan isi token**. Lab login ke setiap akun di daftar
   (bisa diubah: akun mana dan berapa banyak) dan menyimpan token-nya di memori halaman. Link berbentuk
   `/app/lab#<password>` mengisi kolom password otomatis; bagian setelah `#` tidak pernah dikirim ke server.
2. **Angka.** Stok awal produk uji, unit per order, dan jumlah request bersamaan (2 sampai 20).
3. **Kasus.** Jalankan satu per satu atau **Jalankan semua**. Sebelum mengirim apa pun, lab memeriksa prasyaratnya
   dan tidak berjalan bila ada yang kurang: akun belum login atau token kedaluwarsa, tidak ada customer, admin,
   atau pengelola produk, angka di luar batas, atau unit per order melebihi stok awal. Hal yang membuat sebuah
   kasus kurang bermakna (misalnya stok cukup untuk semua order di Skenario A) ditampilkan sebagai peringatan.

| Kasus | Yang dikirim | Yang diperiksa |
|---|---|---|
| Skenario A | N order bersamaan dari beberapa customer untuk satu produk | jumlah 201 dan 422, stok akhir, tidak pernah minus |
| Skenario B | Shipped dan Cancel bersamaan dari dua admin, dengan `If-Match` | tepat satu 200, sisanya 409, status dan stok akhir |
| Skenario C | N submit bersamaan dengan `Idempotency-Key` yang sama | satu order, sisanya `Idempotent-Replayed`, stok terpotong sekali |
| Alur status | Pending → Confirmed → Shipped → Delivered, lalu mencoba mengubahnya lagi | status akhir tidak bisa diubah (422) |
| Cancel | order, cancel, cancel lagi | stok kembali tepat sekali |
| Validasi dan error | stok kurang, quantity 0, tanpa key, tanpa token, tanpa izin, transisi tidak valid, key dipakai ulang | 422, 400, 400, 401, 403, 422, 422, 404 dan format error yang sama |

Setiap kasus menampilkan pemeriksaannya (✓ atau ✗), lalu setiap request: pelaku, status, waktu, header yang dikirim,
body, `X-Correlation-ID`, dan jawaban lengkapnya. Tiap kasus membuat produk ujinya sendiri bernama `LAB …`, jadi
angkanya bisa ditebak dan data lain tidak tersentuh; produk dan order uji itu tertinggal di database.

### Mulai cepat untuk reviewer

Soal tidak meminta login, tetapi pelakunya "user" dan "admin", sehingga API ini memakai token. Artinya ada satu
langkah tambahan: **login dulu**, lalu kirim `Authorization: Bearer <accessToken>`.

| Akun demo | Role | Bisa apa |
|---|---|---|
| `customer1@demo.local` | Customer | membuat, melihat, dan membatalkan order miliknya |
| `admin1@demo.local`, `admin2@demo.local` | Admin | semua order: konfirmasi, kirim, selesaikan, batalkan |
| `warehouse1@demo.local` | Warehouse | kirim dan selesaikan order, kelola produk dan stok |

Password akun demo ditentukan saat seeding lewat `Seed__DemoPassword` (tidak ada password di repo).

- Swagger UI: `http://localhost:5080/swagger` → `POST /auth/login` → salin `accessToken` → tombol **Authorize**.
- Atau buka [`api.http`](api.http): request login menyimpan token untuk request berikutnya.
- UI: `http://localhost:5080/app`.

### Prasyarat

- .NET SDK 10
- PostgreSQL: yang sudah terpasang (beserta `psql`), Docker, atau project Neon. Docker tidak wajib
- Docker juga dipakai integration test (Testcontainers), kecuali `OMS_TEST_POSTGRES` diisi

### Satu perintah

```bash
git clone https://github.com/theCrudify/order-management.git
cd order-management
scripts/setup.sh          # Windows: pwsh scripts/setup.ps1
```

Skrip itu menyiapkan database (lihat di bawah), membuat schema, mengisi data awal (role, permission, 12 produk),
membuat akun SuperAdmin dan 10 akun demo, mengisi 30 order contoh, lalu menjalankan aplikasi di
`http://localhost:5080`. Password dibuat acak, ditampilkan di akhir bersama link Lab yang sudah berisi password,
dan disimpan di `.env` (tidak ikut git). Menjalankannya lagi aman: data yang sudah ada tidak diubah, jadi perintah
yang sama dipakai untuk menyalakan aplikasi berikutnya. `--no-run` (`-NoRun`) menyiapkan semuanya tanpa menjalankan
aplikasi.

Database yang dipakai, menurut urutan ini:

1. Server PostgreSQL yang Anda tunjuk, bila `PGHOST` diisi. Database-nya dibuat otomatis:
   `PGHOST=127.0.0.1 PGPORT=5432 PGUSER=postgres PGPASSWORD=... PGDATABASE=oms scripts/setup.sh`
2. PostgreSQL di Docker (`docker compose`), bila Docker terpasang.
3. PostgreSQL di `localhost:5432` dengan user `postgres` dan password `postgres`, bila Docker tidak ada.

Pilihan 1 dan 3 membutuhkan `psql`. Bila server tidak bisa dihubungi, skrip berhenti sebelum membuat apa pun dan
menyebutkan variabel yang perlu diisi.

### Langkah manual

Isi skrip di atas, satu per satu:

```bash
# 1. Database: Neon atau lokal:
docker compose up -d

# 2. Secret disimpan di luar repo
dotnet user-secrets set "ConnectionStrings:Default" \
  "Host=localhost;Port=5432;Database=oms;Username=postgres;Password=postgres" --project src/Api
dotnet user-secrets set "Auth:Jwt:SigningKey" "$(openssl rand -base64 48)" --project src/Api

# 3. Schema (atau jalankan database/schema.sql)
dotnet tool restore
dotnet build   # dotnet ef butuh project yang sudah di-restore
dotnet ef database update -p src/Database -s src/Api

# 4. Data awal: permission, role, 12 produk
psql "postgresql://postgres:postgres@localhost:5432/oms" -f database/seed.sql

# 5. Akun (password dibaca dari environment, minimal 10 karakter)
export Seed__SuperAdminPassword='<pilih sendiri>'
dotnet run --project src/Api -- create-superadmin --email owner@example.com
export Seed__DemoPassword='<pilih sendiri>'
dotnet run --project src/Api -- seed-demo-users

# 6. (opsional) 30 order contoh
psql "postgresql://postgres:postgres@localhost:5432/oms" -f database/seed-demo.sql

# 7. Jalankan
dotnet run --project src/Api
```

API ada di root (`/orders`, `/products`), UI di `/app`, Swagger UI di `/swagger` (aktif di Development, atau bila
`ApiDocs__Enabled=true`). Daftar seluruh konfigurasi ada di bagian [Deploy](#deploy).

## 4. Daftar endpoint

Kolom Asal: **SOAL** = diminta soal, **TAMBAHAN** = di luar soal.

| Method | Path | Asal | Keterangan |
|---|---|---|---|
| POST | `/orders` | SOAL | Membuat order. Wajib header `Idempotency-Key` |
| GET | `/orders/{id}` | SOAL | Detail order. Respons membawa `ETag` berisi versi |
| GET | `/orders` | SOAL | Filter `status`, `customerId`, `fromDate`, `toDate`; `page`, `pageSize`; `sortBy`, `sortDir` |
| PATCH | `/orders/{id}/status` | SOAL | Body `{ "status": "Confirmed" }`. Opsional: `reason`, header `If-Match`, `Idempotency-Key` |
| POST | `/orders/{id}/cancel` | SOAL | Tanpa body, atau `{ "reason": "..." }` |
| GET | `/orders/{id}/history` | TAMBAHAN | Riwayat status: dari, ke, oleh siapa, kapan |
| GET/POST/PUT | `/products`, `/products/{id}` | TAMBAHAN | Kelola produk |
| POST | `/products/{id}/restock` | TAMBAHAN | Menambah stok. Wajib `Idempotency-Key` |
| POST | `/auth/login`, `/auth/refresh`, `/auth/logout`, `/auth/logout-all` | TAMBAHAN | Sesi |
| POST | `/auth/register`, `/auth/activate`, `/auth/reset-password`, `/auth/change-password` | TAMBAHAN | Akun |
| GET/DELETE | `/auth/me`, `/auth/sessions`, `/auth/sessions/{id}` | TAMBAHAN | Profil dan sesi aktif |
| * | `/users/...`, `/roles/...`, `/permissions` | TAMBAHAN | Kelola pengguna dan role |
| GET | `/health/live`, `/health/ready` | TAMBAHAN | Health check |

Body request endpoint soal **persis seperti di soal**; tidak ada field wajib tambahan. Satu-satunya tambahan wajib
adalah dua header: `Authorization` dan, pada `POST /orders`, `Idempotency-Key` (alasannya di bagian 6).

### Contoh minimal (bentuk soal)

```bash
BASE=http://localhost:5080

# Login
TOKEN=$(curl -s -X POST $BASE/auth/login -H 'Content-Type: application/json' \
  -d '{"email":"admin1@demo.local","password":"<password demo>"}' | jq -r .accessToken)

# Create Order
curl -s -X POST $BASE/orders \
  -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -H "Idempotency-Key: $(uuidgen)" \
  -d '{
        "customerId": "30000000-0000-0000-0000-000000000011",
        "items": [{ "productId": "10000000-0000-0000-0000-000000000001", "quantity": 2 }],
        "shippingAddress": "Jl. Merdeka No. 10, Bandung"
      }'

# Get, List, Update Status, Cancel
curl -s $BASE/orders/<id> -H "Authorization: Bearer $TOKEN"
curl -s "$BASE/orders?status=Pending&customerId=30000000-0000-0000-0000-000000000011&fromDate=2026-01-01&toDate=2026-12-31&page=1&pageSize=20" \
  -H "Authorization: Bearer $TOKEN"
curl -s -X PATCH $BASE/orders/<id>/status -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' -d '{"status":"Confirmed"}'
curl -s -X POST $BASE/orders/<id>/cancel -H "Authorization: Bearer $TOKEN"
```

### Contoh dengan bagian opsional

```bash
curl -s -X PATCH $BASE/orders/<id>/status -H "Authorization: Bearer $TOKEN" \
  -H 'Content-Type: application/json' \
  -H 'If-Match: "2"' \
  -H 'X-Correlation-ID: tiket-4711' \
  -H "Idempotency-Key: $(uuidgen)" \
  -d '{"status":"Shipped","reason":"Diambil kurir pukul 14.00"}'
```

## 5. Pilihan database dan alasannya

**PostgreSQL**, di-host di **Neon**.

- Inti solusi stok adalah `UPDATE … WHERE stock_quantity >= n RETURNING …`: satu statement yang memeriksa,
  memotong, dan mengembalikan harga sekaligus. PostgreSQL mengunci baris selama statement itu, sehingga tidak
  perlu lock di aplikasi.
- `INSERT … ON CONFLICT` dipakai untuk mengklaim idempotency key; request kedua dengan key yang sama **menunggu**
  transaksi pertama selesai, dan itulah yang menyelesaikan Skenario C.
- `CHECK (stock_quantity >= 0)` menjadi jaring pengaman terakhir: bug aplikasi pun tidak bisa membuat stok minus.
- Sequence untuk nomor order, index komposit untuk filter list, advisory lock untuk job pembersihan.
- **Kenapa bukan SQLite:** satu penulis pada satu waktu, sehingga skenario concurrency di soal tidak teruji secara
  bermakna. **Kenapa bukan SQL Server:** sama mampunya, tetapi PostgreSQL gratis, mudah dijalankan di CI lewat
  container, dan tersedia terkelola (serverless) di Neon.
- **Neon** dipakai murni sebagai PostgreSQL terkelola: paket gratis, region Singapura (sama dengan server aplikasi),
  dan koneksi langsung (bukan pooler) supaya migration bisa mengambil lock-nya. Semua tabel ada di schema `oms`
  (bukan `public`) dengan Row Level Security aktif tanpa policy, sehingga tidak ada yang terbaca lewat API database lain.

Schema tersedia dalam dua bentuk yang setara: EF Core migration dan [`database/schema.sql`](database/schema.sql).

## 6. Idempotency: strategi dan justifikasi

**Strategi:** klien mengirim header `Idempotency-Key` (UUID baru per niat membuat order). Server:

1. Mengklaim key dengan `INSERT` ke `oms.idempotency_records` (primary key `scope, key`) **di dalam transaksi yang
   sama** dengan pembuatan order.
2. Bila klaim berhasil: memproses order, menyimpan respons di baris itu, lalu commit. Key dan order tersimpan
   bersama atau tidak sama sekali.
3. Bila key sudah ada: membandingkan hash request. Sama → mengembalikan respons tersimpan dengan header
   `Idempotent-Replayed: true`. Berbeda → `422 IDEMPOTENCY_KEY_REUSED`.

**Kenapa header, bukan hash payload saja?** Dua order yang isinya identik bisa sama-sama sah (customer memang
memesan barang yang sama dua kali). Hash payload tidak bisa membedakan "retry" dari "order kedua"; hanya klien
yang tahu niatnya, dan key adalah cara klien menyatakannya. Ini pola yang sama dengan API pembayaran seperti
Stripe dan draft IETF `Idempotency-Key`.

**Hash payload tetap dipakai**, sebagai pengaman: key yang sama dengan isi berbeda adalah bug klien, dan ditolak
alih-alih diam-diam mengembalikan order yang lain.

**Keputusan lain:**

- **Kegagalan tidak disimpan.** Bila order ditolak (misalnya stok kurang), transaksi rollback dan key ikut hilang,
  sehingga klien boleh mencoba lagi dengan key yang sama setelah stok tersedia.
- **Scope key** adalah operasi + user (`orders.create:{userId}`): key milik satu user tidak bisa membaca respons
  user lain.
- **Retensi 24 jam**, dibersihkan job latar belakang. Cukup panjang untuk retry jaringan, cukup pendek agar tabel
  tidak tumbuh tanpa batas.
- **Wajib di `POST /orders`** karena di situlah double order terjadi. Tanpa key jawabannya
  `400 IDEMPOTENCY_KEY_REQUIRED`, lebih baik daripada menerima request yang tidak bisa dilindungi.

## 7. Concurrency: Skenario A, B, C

### Skenario A: stok 15, dua user memesan 10 bersamaan

**Masalah:** "baca stok, periksa, lalu tulis" memberi celah: keduanya membaca 15 dan keduanya lolos.

**Strategi:** tidak ada langkah baca terpisah. Pemeriksaan dan pemotongan adalah satu statement:

```sql
UPDATE oms.products
SET stock_quantity = stock_quantity - @quantity, version = version + 1, updated_at = @now
WHERE id = @productId AND stock_quantity >= @quantity
RETURNING id, name, price, stock_quantity
```

Transaksi kedua menunggu row lock transaksi pertama, lalu PostgreSQL mengevaluasi ulang `WHERE` terhadap nilai
yang sudah di-commit (5 >= 10 salah), sehingga 0 baris terkena dan order kedua ditolak dengan
`422 INSUFFICIENT_STOCK`. Hasil: tepat satu order, stok akhir 5.

**Alternatif yang ditolak:** `SELECT … FOR UPDATE` (benar, tetapi dua round trip dan lock ditahan lebih lama);
isolation `SERIALIZABLE` (benar, tetapi butuh retry untuk serialization failure di setiap jalur tulis); lock
in-memory atau `lock` C# (salah begitu ada dua instance); Redis lock (komponen baru untuk masalah yang sudah
diselesaikan database).

**Test:** `StockConcurrencyTests.ScenarioA_Stock15_TwoUsersOrderTenEach_ExactlyOneSucceeds` (20 putaran),
`FiftyOrdersForTwentyUnits_SellExactlyTwenty`.

### Skenario B: dua admin, Shipped dan Cancelled bersamaan

**Masalah:** keduanya membaca Confirmed, keduanya menganggap transisinya sah, yang terakhir menimpa yang pertama.
Lebih buruk lagi, cancel yang "menang belakangan" mengembalikan stok barang yang sudah dikirim.

**Strategi:** optimistic concurrency. Setiap order punya kolom `version`; update hanya mengenai baris bila
versinya masih sama dengan yang dibaca:

```sql
UPDATE oms.orders SET status = @new, version = version + 1, ... WHERE id = @id AND version = @versionRead
```

Yang kalah mengenai 0 baris dan mendapat `409 CONCURRENCY_CONFLICT` dengan `meta.currentStatus`,
`meta.currentVersion`, dan `meta.lastChangedBy`. **Stok baru dikembalikan setelah update status ini berhasil**,
sehingga cancel yang kalah tidak menyentuh stok. Klien boleh mengirim `If-Match: "<version>"` agar keputusan yang
dibuat berdasarkan layar basi juga ditolak; tanpa `If-Match` pun tetap hanya satu yang menang.

**Alternatif yang ditolak:** pessimistic lock (`FOR UPDATE`) membuat admin kedua menunggu lalu gagal karena
transisi tidak valid: hasilnya benar, tetapi pesannya menyesatkan ("transisi tidak valid", bukan "sudah diubah
orang lain"). Last-write-wins adalah masalah yang dikeluhkan klien.

**Test:** `StatusConcurrencyTests.ScenarioB_ShipAndCancelAtTheSameTime_ExactlyOneWins_TheOtherGets409`
(20 putaran), `ScenarioB_WithoutIfMatch_StillLetsOnlyOneWin`.

### Skenario C: key yang sama, request kedua datang sebelum yang pertama commit

**Masalah:** pola "cari key → tidak ada → proses" gagal di sini: request kedua tidak melihat key yang belum
di-commit, lalu ikut membuat order.

**Strategi:** key di-klaim dengan `INSERT … ON CONFLICT` pada primary key, sebagai statement pertama transaksi.
`INSERT` kedua dengan key yang sama **diblokir oleh PostgreSQL** sampai transaksi pertama selesai:

- pertama commit → yang kedua melihat baris itu, tidak mengklaim, lalu mengembalikan respons tersimpan;
- pertama rollback → yang kedua berhasil mengklaim dan memproses sendiri.

Tidak ada jendela waktu di antara "cek" dan "simpan" karena keduanya adalah satu operasi di database.

**Alternatif yang ditolak:** menyimpan key di transaksi terpisah sebelum order (crash di antaranya meninggalkan
key tanpa order, sehingga retry dijawab "sedang diproses" selamanya); lock terdistribusi (komponen baru);
mengandalkan unique constraint di tabel order (tidak berlaku untuk operasi lain seperti restock).

**Test:** `IdempotencyConcurrencyTests.ScenarioC_TwoRequestsWithTheSameKey_CreateOneOrder` (20 putaran),
`ScenarioC_TwentyRequestsWithTheSameKey_CreateOneOrder`,
`ScenarioC_Deterministic_TheSecondRequestWaitsForTheFirstToCommit_ThenReplays`.

Ketiga skenario juga diulang terhadap **dua instance aplikasi** yang berbagi satu database
(`MultiInstanceTests`), untuk membuktikan tidak ada yang bergantung pada state di memori.

## 8. Race condition lain

Soal meminta minimal dua. Yang ditemukan dan ditangani, masing-masing dengan test:

| # | Skenario | Dampak bila dibiarkan | Pencegahan | Test |
|---|---|---|---|---|
| 1 | Order yang sama di-cancel dua kali bersamaan | Stok dikembalikan dua kali | Stok hanya dikembalikan oleh request yang update status-nya mengenai baris | `StatusConcurrencyTests.TenCancelsAtOnce_ReturnTheStockExactlyOnce` |
| 2 | Dua restock paralel pada produk yang sama | Lost update: satu restock hilang | `SET stock_quantity = stock_quantity + n`, bukan baca lalu tulis | `ProductConcurrencyTests.TwentyConcurrentRestocks_AllCount` |
| 3 | Dua order memuat produk yang sama dengan urutan terbalik | Deadlock | Item diurutkan per `productId` sebelum stok dipotong | `StockConcurrencyTests.OrdersListingTheSameProductsInOppositeOrder_DoNotDeadlock` |
| 4 | Restock bersamaan dengan order | Unit hilang atau muncul | Keduanya lewat `StockLedger` | `OtherRaceConditionTests.RestockingWhileOrdering_LosesNoUnit` |
| 5 | Harga produk diubah saat order dibuat | Total tidak cocok dengan harga item | Harga diambil dari `RETURNING` statement yang memotong stok | `OtherRaceConditionTests.ChangingThePriceWhileOrdering_GivesEachOrderOnePriceThatAddsUp` |
| 6 | Banyak order dibuat bersamaan | Nomor order kembar | Sequence database | `OtherRaceConditionTests.FiftyOrdersAtOnce_GetFiftyDifferentOrderNumbers` |
| 7 | Satu item kehabisan stok di tengah order multi-item | Stok item lain terlanjur terpotong | Satu transaksi; rollback seluruhnya | `StockConcurrencyTests.ConcurrentOrdersWhereOneItemRunsOut_RollBackTheirOtherItems` |
| 8 | Cancel bersamaan dengan order lain pada produk yang sama | Stok tidak konsisten | Sama dengan #1 dan #4 | `StatusConcurrencyTests.CancellingWhileOthersOrderTheSameProduct_KeepsTheStockConsistent` |
| 9 | Key sama, isi berbeda, bersamaan | Order yang salah dikembalikan | Hash dibandingkan setelah menunggu | `IdempotencyConcurrencyTests.SameKeyWithDifferentRequestsAtOnce_OneIsCreated_TheOtherIs422` |
| 10 | Pemegang key gagal saat request lain menunggu | Penunggu ikut gagal atau key menggantung | Key ikut rollback; penunggu memproses sendiri | `IdempotencyConcurrencyTests.WhenTheFirstRequestFails_TheWaitingOneRunsOnItsOwn_AndNoKeyIsKept` |
| 11 | Retry restock | Stok bertambah dua kali | `Idempotency-Key` wajib pada restock | `IdempotencyConcurrencyTests.TenRestocksWithTheSameKey_AddTheStockOnce` |
| 12 | Job pembersihan berjalan di dua instance | Kerja ganda dan saling mengunci | Advisory lock tingkat transaksi | `ExpiredDataCleanupTests.TwoInstancesAtOnce_DoNotGetInEachOthersWay` |
| 13 | Klien memutus koneksi di tengah create | Stok terpotong tanpa order | Transaksi rollback | `OtherRaceConditionTests.RequestsAbandonedByTheClient_NeverLeaveStockTakenWithoutAnOrder` |

Di sisi login juga ada: refresh token yang sama dipakai 10 kali bersamaan hanya ditukar sekali, dan 20 password
salah bersamaan semuanya terhitung (`AuthConcurrencyTests`).

## 9. Error handling

Semua error memakai satu bentuk (RFC 9457 `application/problem+json`) dengan `code` yang stabil untuk klien:

```json
{
  "type": "https://httpstatuses.io/422",
  "title": "Business rule violated",
  "status": 422,
  "detail": "Stock for product '1000…0001' is insufficient. Requested 10, available 5.",
  "instance": "/orders",
  "code": "INSUFFICIENT_STOCK",
  "meta": { "productId": "10000000-0000-0000-0000-000000000001", "requested": 10, "available": 5 },
  "traceId": "00-264b77eb…-00",
  "correlationId": "856c09a65716…"
}
```

| Status | Kapan | `code` |
|---|---|---|
| 400 | Body atau query tidak valid; `errors` berisi pesan per field | `VALIDATION_FAILED`, `MALFORMED_REQUEST`, `IDEMPOTENCY_KEY_REQUIRED`, `IDEMPOTENCY_KEY_INVALID` |
| 401 | Belum login, token salah atau kedaluwarsa | `UNAUTHENTICATED`, `TOKEN_EXPIRED`, `TOKEN_STALE`, `INVALID_CREDENTIALS` |
| 403 | Tidak punya izin; `meta.requiredPermission` | `FORBIDDEN` |
| 404 | Tidak ada, atau milik orang lain | `ORDER_NOT_FOUND`, `PRODUCT_NOT_FOUND` |
| 409 | Kalah balapan dengan perubahan lain | `CONCURRENCY_CONFLICT`, `DUPLICATE_RESOURCE` |
| 422 | Request valid tetapi melanggar aturan bisnis | `INSUFFICIENT_STOCK`, `INVALID_STATUS_TRANSITION`, `ORDER_NOT_CANCELLABLE`, `IDEMPOTENCY_KEY_REUSED`, `UNKNOWN_CUSTOMER` |
| 429 | Terlalu banyak percobaan login | `RATE_LIMITED`, `ACCOUNT_LOCKED` |
| 500 | Kesalahan tak terduga; tanpa stack trace atau detail internal | `INTERNAL_ERROR` |

**Kenapa 422 untuk stok kurang, bukan 409?** 409 dipakai untuk "keadaan berubah karena orang lain, baca ulang lalu
coba lagi". Stok kurang adalah aturan bisnis: mengulang request yang sama tidak akan berhasil.

## 10. Logging dan tracing

Serilog, JSON terstruktur ke stdout. Tidak ada `Console.WriteLine` (dilarang lewat `BannedSymbols.txt`).

```json
{"@t":"2026-12-10T08:19:40.73Z","@mt":"HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms",
 "RequestMethod":"POST","RequestPath":"/orders","StatusCode":422,"Elapsed":17.5,"@l":"Warning",
 "CorrelationId":"856c09a65716…","UserId":"30000000-…-0011","IdempotencyKey":"7c1d…","Application":"OrderManagement.Api"}
```

**Melacak satu request:** setiap respons membawa header `X-Correlation-ID` (dari klien bila dikirim, dibuat server
bila tidak). ID yang sama ada di body error, di UI (dengan tombol salin), dan di setiap baris log request itu.
Customer menyebutkan ID-nya, lalu satu pencarian log menemukan seluruh jejaknya.

**Yang sengaja tidak di-log:** password, token, header `Authorization`, cookie, isi body, dan alamat pengiriman
(`AuthFlowTests.Logs_NeverContainPasswordsOrTokens`).

## 11. Testing

719 test: 216 unit, 438 integration (33 di antaranya concurrency), 55 komponen web, 10 browser.

```bash
scripts/test.sh                # unit + integration + web
scripts/test.sh --concurrency  # Skenario A, B, C dan race lain
scripts/test.sh --web          # komponen web saja (tanpa database)
scripts/test.sh --e2e          # browser (butuh browser, lihat komentar di script)
scripts/test.sh --all          # semuanya, termasuk browser
scripts/test.sh --coverage     # unit + integration + web, dengan laporan coverage di ./coverage
```

Di Windows: `scripts/test.ps1` dengan `-Concurrency`, `-Web`, `-E2E`, `-All`, atau `-Coverage`.

**Tanpa Docker.** Integration test dan test browser menyalakan PostgreSQL lewat Testcontainers. Untuk memakai
server PostgreSQL yang sudah ada (database test dibuat dan dihapus sendiri):

```bash
export OMS_TEST_POSTGRES="Host=127.0.0.1;Port=5432;Username=postgres;Password=..."
E2E_BROWSER_CHANNEL=chrome scripts/test.sh --all   # memakai Chrome yang sudah terpasang
```

**Satu skenario atau satu kelas saja:**

```bash
dotnet test --project tests/OrderManagement.IntegrationTests -- --filter-method "*ScenarioA*"   # atau B, C
dotnet test --project tests/OrderManagement.IntegrationTests -- --filter-class "*SoalContractTests"
```

**Smoke test terhadap server yang sudah di-deploy** (login, produk, buat order, cancel; meninggalkan satu produk
`SMOKE-…` dan satu order yang sudah dibatalkan):

```bash
SMOKE_BASE_URL=https://order-management-flax-one.vercel.app SMOKE_PASSWORD='<password demo>' \
  dotnet test --project tests/OrderManagement.SmokeTests
```

**Uji beban** (lokal, dengan pemeriksaan kebenaran data sesudahnya):
`dotnet run -c Release --project tests/OrderManagement.LoadTests`.

**CI.** Setiap push menjalankan `.github/workflows/ci.yml`: build dengan warning sebagai error, pemeriksaan format,
pemeriksaan paket yang rentan, lalu unit, integration, web, dan test browser.

| Lapisan | Alat | Menguji |
|---|---|---|
| Unit | xUnit v3, Shouldly | Aturan domain (25 kombinasi transisi), validator, hash request, pemetaan error, aturan arsitektur |
| Integration | `WebApplicationFactory`, Testcontainers PostgreSQL, Respawn | API asli terhadap PostgreSQL asli |
| Concurrency | idem + `ConcurrentRunner` (barrier agar request benar-benar bersamaan) | Skenario A, B, C dan 13 race lain, diulang 20 putaran |
| Komponen web | bUnit | Form order, halaman order, login, klien API terhadap server tiruan |
| Browser | Playwright .NET | Empat masalah klien di browser sungguhan, dan lab pengujian menjalankan keenam kasusnya |

**Kenapa test ini yang dipilih.** Risiko terbesar di soal bukan logika CRUD, melainkan apa yang terjadi saat dua
hal terjadi bersamaan. Karena itu:

- **Tidak ada database in-memory atau SQLite.** Row lock, `ON CONFLICT`, dan `CHECK` adalah inti solusi; tiruannya
  akan membuat test hijau untuk kode yang salah.
- **Test concurrency memakai barrier dan diulang.** Sekali lulus belum membuktikan apa-apa untuk race condition.
- **`SoalContractTests` mengunci kontrak soal:** path, body, dan nama field persis seperti di dokumen soal, sehingga
  tambahan apa pun tidak bisa diam-diam merusak yang diminta.
- **`AccessMatrixTests` gagal bila ada endpoint baru tanpa aturan akses.**

Coverage keseluruhan: line 97,3%, branch 90,2%. Per lapisan (line): semua Domain, Contracts, SharedKernel 100%; Application 97,9–100%; Infrastructure 95,8–98,6%; Api 96%.
`Database` 47%: `OmsDbContextFactory` hanya dipakai `dotnet ef`, dan properti `DbSet` tidak dipakai karena repository memanggil `Set<T>()`.

## 12. Arsitektur

Server dibagi menjadi **modul per fitur bisnis** (Orders, Products, Identity), dan tiap modul dibagi lagi menjadi
**tiga lapisan** (Domain, Application, Infrastructure). Setiap kotak di bawah adalah project tersendiri, jadi
batasnya dijaga **compiler**: project yang tidak punya referensi tidak bisa memakai kode project lain.

```mermaid
flowchart LR
    subgraph Orders
        OD[Domain] --- OA[Application] --- OI[Infrastructure]
    end
    subgraph Products
        PD[Domain] --- PA[Application] --- PI[Infrastructure]
    end
    subgraph Identity
        ID[Domain] --- IA[Application] --- II[Infrastructure]
    end
    OA -->|potong stok| PA
    OA -->|cek customer| IA
    Api[Api: routes] --> Database[Database: DbContext + migration]
    Database --> OI & PI & II
```

Aturan yang dijaga compiler (dan diperiksa lagi oleh `LayeringTests`):

- **Domain** hanya mengenal `SharedKernel`: tidak tahu database maupun HTTP.
- **Application** tidak bisa memakai Infrastructure, EF Core, atau ASP.NET Core.
- **Orders boleh memakai Products dan Identity, tidak sebaliknya.** Products dan Identity tidak tahu Orders ada.
- **Common** (unit of work, idempotency, cek permission) tidak mengenal modul mana pun.
- Hanya **Database** yang mengenal semua tabel. Repository di modul hanya melihat `DbContext`, jadi satu order,
  potongan stoknya, dan catatan idempotency tetap commit dalam **satu transaksi**.

Lapisan yang diminta soal: **DTO** dan **Validation** di `Contracts`, **Service** di `Modules/*/Application`,
**Repository** di `Modules/*/Infrastructure`, **Routes** di `Api/Endpoints`. Aturan "hanya `StockLedger` yang
boleh menulis stok" juga dijaga test.

```mermaid
sequenceDiagram
    participant C as Klien
    participant A as API
    participant DB as PostgreSQL
    C->>A: POST /orders + Idempotency-Key
    A->>A: validasi body, cek izin
    A->>DB: BEGIN
    A->>DB: INSERT idempotency_records ON CONFLICT (klaim key)
    alt key baru
        loop tiap item, urut productId
            A->>DB: UPDATE products SET stock = stock - n WHERE stock >= n RETURNING harga
        end
        alt semua stok cukup
            A->>DB: INSERT order, items, riwayat; simpan respons di baris key
            A->>DB: COMMIT
            A-->>C: 201 Created
        else ada yang kurang
            A->>DB: ROLLBACK (key ikut hilang)
            A-->>C: 422 INSUFFICIENT_STOCK
        end
    else key sudah selesai diproses
        A->>DB: ROLLBACK
        A-->>C: respons tersimpan + Idempotent-Replayed: true
    end
```

```
src/
  Api/                      routes, filter, middleware, error handling, startup
  Database/                 OmsDbContext + migration (satu-satunya yang mengenal semua tabel)
  Modules/
    Orders/                 Domain/ Application/ Infrastructure/
    Products/               Domain/ Application/ Infrastructure/   (termasuk StockLedger)
    Identity/               Domain/ Application/ Infrastructure/   (login, token, user, role)
  Common/
    Kernel/                 kode error, permission, exception umum, Money
    Contracts/              DTO + validator per fitur (dipakai server dan browser)
    Application/            IUnitOfWork, idempotency, cek permission
    Infrastructure/         unit of work, repository idempotency, helper SQL
  Frontend/
    Web/                    UI Blazor WebAssembly
    UI/                     komponen Razor generik
tests/
  UnitTests, IntegrationTests, Web.Tests, E2ETests, LoadTests, SmokeTests, Testing (fixture bersama)
database/   schema.sql, seed.sql, seed-demo.sql
docs/img/   screenshot UI
```

Untuk memahami satu fitur, buka satu folder modul. Contoh untuk Order:

| Lapisan | Tempat | Isi |
|---|---|---|
| Routes | `Api/Endpoints/OrderEndpoints.cs` | path, header, kode status |
| DTO + validasi | `Common/Contracts/Orders/` | `CreateOrderRequest` dan `CreateOrderRequestValidator` berdampingan |
| Aturan domain | `Modules/Orders/Domain/` | `Order`, `OrderStatusTransitions`, exception order |
| Service | `Modules/Orders/Application/` | `OrderService` dan interface repository yang dipakainya |
| Repository | `Modules/Orders/Infrastructure/` | `OrderRepository`, pemetaan tabel EF Core, `AddOrdersModule()` |
| UI | `Frontend/Web/Pages/Orders/` | halaman Blazor |
| Test | `tests/*/Orders/` | unit, integration, concurrency |

Products dan Identity mengikuti pola yang sama.

## 13. Di luar soal

Bagian ini tidak diminta soal. Semuanya opsional bagi klien API, kecuali login.

**Login dan RBAC.** Soal menyebut "user" dan "admin", jadi API perlu tahu siapa yang memanggil. Access token JWT
(15 menit), refresh token (7 hari, sekali pakai dan dirotasi; pemakaian ulang mencabut seluruh sesi), token sekali
pakai untuk aktivasi dan reset password. Password di-hash dengan PBKDF2 (`PasswordHasher` ASP.NET Core Identity); refresh token disimpan sebagai hash; akun
terkunci 15 menit setelah 5 kali gagal. Izin berbasis **permission**, bukan nama role, sehingga role bisa diubah
tanpa mengubah kode.

**UI Blazor WebAssembly** di `/app`: daftar order dengan filter, form order, halaman detail dengan tombol sesuai
`allowedTransitions` dari server, produk, akun, pengguna, role, dan lab pengujian (`/app/lab`). Access token hanya di memori; refresh token di
cookie HttpOnly.

**Endpoint produk dan riwayat status**, supaya stok bisa dikelola dan perubahan status bisa diaudit.

**Performa.** Load runner dengan pemeriksaan kebenaran ada di `tests/OrderManagement.LoadTests`.

**Kualitas kode.** `TreatWarningsAsErrors`, analyzer, `BannedSymbols.txt`, dan test arsitektur.

## 14. Trade-off dan keterbatasan

- Reviewer harus login dulu: satu langkah lebih banyak daripada yang tertulis di soal.
- `Idempotency-Key` wajib pada `POST /orders`. Soal meminta idempotency; mewajibkan key dipilih agar tidak ada
  request tanpa perlindungan.
- Order untuk **produk yang sama** diproses berurutan oleh row lock (373 req/dtk pada uji "hot product"
  dibanding 1.198 req/dtk bila tersebar). Benar lebih diutamakan daripada cepat.
- Tidak ada email: token aktivasi dan reset diserahkan lewat admin.
- Tanpa MFA. Access token HS256 dengan satu signing key bersama.
- Pemeriksaan `token_version` menambah satu query per request, sebagai harga pencabutan token seketika.
- `If-Match` opsional: klien yang tidak mengirimnya tetap aman dari lost update, tetapi tidak dari keputusan yang
  dibuat berdasarkan layar basi.
- `shippingAddress` teks bebas, seperti di soal. Tidak ada outbox atau event. Satu region.
- Halaman UI kelola pengguna, role, akun, dan produk hanya diuji manual.

## 15. Future work

MFA; pengiriman token lewat email; kunci asimetris (RS256/ES256) + JWKS; SSO/OIDC; audit log terpisah; outbox +
message broker untuk notifikasi; reservasi stok dengan batas waktu; keyset pagination untuk list yang sangat besar.

## Deploy

| Konfigurasi | Wajib | Isi |
|---|---|---|
| `ConnectionStrings__Default` | ya | Connection string PostgreSQL (contoh di [`.env.example`](.env.example)) |
| `Auth__Jwt__SigningKey` | ya | Nilai acak minimal 32 byte, misalnya `openssl rand -base64 48` |
| `Auth__AllowSelfRegistration` | tidak | `false` di demo: akun dibuat admin |
| `ApiDocs__Enabled` | tidak | `true` untuk membuka Swagger UI di luar Development |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | di balik proxy | `true`, supaya skema dan IP klien terbaca benar |
| `Seed__SuperAdminPassword`, `Seed__DemoPassword` | hanya untuk CLI akun | Dipakai `create-superadmin` dan `seed-demo-users` |

Tidak ada secret di repo: secara lokal semuanya di `dotnet user-secrets`, di server sebagai environment variable.

Demo berjalan di Vercel (paket gratis) dengan database di Neon: https://order-management-flax-one.vercel.app.
Vercel tidak menjalankan .NET secara langsung, jadi [`vercel.json`](vercel.json) memasang .NET SDK saat build dan
menjalankan `dotnet publish` (self-contained, linux-x64), lalu fungsi Node di [`api/index.js`](api/index.js)
menyalakan hasilnya dan meneruskan setiap request ke sana. API dan UI tetap satu aplikasi yang sama. Setiap push ke
`main` di-deploy otomatis. Untuk host yang menjalankan container, `Dockerfile` dan `render.yaml` juga disertakan.

Fungsi gratis tidur saat sepi, sehingga request pertama setelahnya bisa memakan sekitar 5–15 detik.
Uji concurrency dan uji beban dijalankan lokal, bukan terhadap server demo.
