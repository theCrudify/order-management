-- Data dasar: 12 produk contoh perusahaan distribusi. Aman dijalankan berulang kali.
-- Jalankan setelah schema.sql. Role, permission, dan akun ditambahkan terpisah.
INSERT INTO oms.products (id, name, stock_quantity, price, version, created_at, updated_at) VALUES
  ('10000000-0000-0000-0000-000000000001', 'Product X',                      15,     125000.00, 1, now(), now()), -- Skenario A: stok 15
  ('10000000-0000-0000-0000-000000000002', 'Beras Premium 5kg',              240,     78500.00, 1, now(), now()),
  ('10000000-0000-0000-0000-000000000003', 'Minyak Goreng 2L',               180,     38900.00, 1, now(), now()),
  ('10000000-0000-0000-0000-000000000004', 'Gula Pasir 1kg',                 320,     17500.00, 1, now(), now()),
  ('10000000-0000-0000-0000-000000000005', 'Kopi Arabica 1kg',                60,    185000.00, 1, now(), now()),
  ('10000000-0000-0000-0000-000000000006', 'Teh Celup isi 100',              150,     24500.00, 1, now(), now()),
  ('10000000-0000-0000-0000-000000000007', 'Mie Instan Goreng (dus isi 40)', 400,    118000.00, 1, now(), now()),
  ('10000000-0000-0000-0000-000000000008', 'Susu UHT 1L (dus isi 12)',        90,    216000.00, 1, now(), now()),
  ('10000000-0000-0000-0000-000000000009', 'Tepung Terigu 1kg',                0,     13500.00, 1, now(), now()), -- stok habis
  ('10000000-0000-0000-0000-000000000010', 'Kecap Manis 600ml',                1,     27000.00, 1, now(), now()), -- stok tinggal 1
  ('10000000-0000-0000-0000-000000000011', 'Air Mineral 600ml (dus isi 24)', 100000,  46000.00, 1, now(), now()), -- stok sangat besar
  ('10000000-0000-0000-0000-000000000012', 'Sabun Cuci Piring 800ml',        130,     16500.00, 1, now(), now())
ON CONFLICT DO NOTHING;
