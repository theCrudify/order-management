-- Data dasar: permission, 4 role bawaan, dan 12 produk contoh. Aman dijalankan berulang kali.
-- Jalankan setelah schema.sql. Tidak memuat akun atau kredensial: akun dibuat lewat perintah CLI.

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

-- Permission: daftar yang sama dengan Permissions.cs (diuji oleh SeedConsistencyTests).
INSERT INTO oms.permissions (code, description, group_name) VALUES
  ('orders.create', 'Create an order for yourself', 'Orders'),
  ('orders.create.any', 'Create an order on behalf of any customer', 'Orders'),
  ('orders.read.own', 'View your own orders', 'Orders'),
  ('orders.read.all', 'View all orders', 'Orders'),
  ('orders.cancel.own', 'Cancel your own orders', 'Orders'),
  ('orders.cancel.any', 'Cancel any order', 'Orders'),
  ('orders.status.confirm', 'Change an order to Confirmed', 'Orders'),
  ('orders.status.ship', 'Change an order to Shipped', 'Orders'),
  ('orders.status.deliver', 'Change an order to Delivered', 'Orders'),
  ('products.read', 'View products and stock', 'Products'),
  ('products.manage', 'Create and edit products', 'Products'),
  ('products.restock', 'Add stock to a product', 'Products'),
  ('users.read', 'View users', 'Users'),
  ('users.manage', 'Create, edit, activate and assign roles to users', 'Users'),
  ('roles.read', 'View roles and permissions', 'Roles'),
  ('roles.manage', 'Create, edit and delete roles', 'Roles')
ON CONFLICT (code) DO UPDATE SET description = EXCLUDED.description, group_name = EXCLUDED.group_name;

-- Role bawaan. Permission awal hanya diberikan saat role baru dibuat, supaya perubahan lewat API tidak tertimpa
-- ketika skrip ini dijalankan ulang. SuperAdmin selalu memegang semua permission.
WITH new_roles AS (
  INSERT INTO oms.roles (id, name, description, is_system, created_at) VALUES
    ('20000000-0000-0000-0000-000000000001', 'Customer', 'Places and follows their own orders', true, now()),
    ('20000000-0000-0000-0000-000000000002', 'Admin', 'Handles orders of every customer', true, now()),
    ('20000000-0000-0000-0000-000000000003', 'Warehouse', 'Ships orders and keeps stock', true, now()),
    ('20000000-0000-0000-0000-000000000004', 'SuperAdmin', 'Full access, including users and roles', true, now())
  ON CONFLICT DO NOTHING
  RETURNING id
)
INSERT INTO oms.role_permissions (role_id, permission_code)
SELECT v.role_id, v.permission_code
FROM (VALUES
  ('20000000-0000-0000-0000-000000000001'::uuid, 'orders.create'),
  ('20000000-0000-0000-0000-000000000001'::uuid, 'orders.read.own'),
  ('20000000-0000-0000-0000-000000000001'::uuid, 'orders.cancel.own'),
  ('20000000-0000-0000-0000-000000000001'::uuid, 'products.read'),
  ('20000000-0000-0000-0000-000000000002'::uuid, 'orders.create.any'),
  ('20000000-0000-0000-0000-000000000002'::uuid, 'orders.read.all'),
  ('20000000-0000-0000-0000-000000000002'::uuid, 'orders.cancel.any'),
  ('20000000-0000-0000-0000-000000000002'::uuid, 'orders.status.confirm'),
  ('20000000-0000-0000-0000-000000000002'::uuid, 'orders.status.ship'),
  ('20000000-0000-0000-0000-000000000002'::uuid, 'orders.status.deliver'),
  ('20000000-0000-0000-0000-000000000002'::uuid, 'products.read'),
  ('20000000-0000-0000-0000-000000000002'::uuid, 'users.read'),
  ('20000000-0000-0000-0000-000000000003'::uuid, 'orders.read.all'),
  ('20000000-0000-0000-0000-000000000003'::uuid, 'orders.status.ship'),
  ('20000000-0000-0000-0000-000000000003'::uuid, 'orders.status.deliver'),
  ('20000000-0000-0000-0000-000000000003'::uuid, 'products.read'),
  ('20000000-0000-0000-0000-000000000003'::uuid, 'products.manage'),
  ('20000000-0000-0000-0000-000000000003'::uuid, 'products.restock'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'orders.create'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'orders.create.any'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'orders.read.own'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'orders.read.all'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'orders.cancel.own'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'orders.cancel.any'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'orders.status.confirm'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'orders.status.ship'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'orders.status.deliver'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'products.read'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'products.manage'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'products.restock'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'users.read'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'users.manage'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'roles.read'),
  ('20000000-0000-0000-0000-000000000004'::uuid, 'roles.manage')
) AS v(role_id, permission_code)
WHERE v.role_id IN (SELECT id FROM new_roles) OR v.role_id = '20000000-0000-0000-0000-000000000004'
ON CONFLICT DO NOTHING;
