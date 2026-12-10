-- Menghapus order demo (item dan riwayatnya ikut terhapus), lalu seed-demo.sql bisa dijalankan lagi.
-- Order yang dibuat lewat aplikasi, produk, dan akun tidak disentuh.
DELETE FROM oms.orders WHERE id::text LIKE '50000000-0000-0000-0000-%';
