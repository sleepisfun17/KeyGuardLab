# KeyGuard Lab

[English](README.md) · **Bahasa Indonesia**

**Alpha untuk uji coba pribadi · Windows x64**

KeyGuard Lab membantu menemukan dan menyaring chatter pada switch keyboard, yaitu saat satu kali menekan tombol terbaca sebagai beberapa input. Aplikasi ini mengukur jeda antartekanan, menunjukkan seberapa sering setiap tombol dipakai, dan memungkinkan Anda mengatur debounce per tombol. Gunakan untuk memeriksa switch yang bermasalah, membuat profil khusus game, atau mencari tombol yang jarang dipakai untuk menukar switch pada keyboard hot-swappable.

[**Unduh penginstal Windows x64**](https://github.com/sleepisfun17/KeyGuardLab/releases/download/v0.1.1-alpha.1/KeyGuardLab-0.1.1-alpha.1-win-x64-setup.exe) · [Prarilis v0.1.1-alpha.1](https://github.com/sleepisfun17/KeyGuardLab/releases/tag/v0.1.1-alpha.1)

![Dasbor KeyGuard Lab dengan peta penggunaan tombol, penanda chatter yang diblokir, dan panel pemeriksaan tombol S](docs/images/keyguard-dashboard.png)

*Dasbor menggunakan data contoh.*

## Mulai menggunakan

1. Unduh penginstal di atas setelah masuk ke akun GitHub yang memiliki akses ke repositori ini.
2. Jalankan file penginstal EXE. Aplikasi dipasang untuk akun Windows Anda dan sudah menyertakan .NET.
3. Buka **KeyGuard Lab** dari menu Start, pilih tata letak keyboard, lalu klik tombol yang ingin diperiksa.

Filter mulai aktif dengan profil yang tersimpan. Profil bawaan memakai debounce **0 ms** per tombol sehingga Anda bisa mengumpulkan data awal sebelum menerapkan debounce. Dasbor terbuka dengan rentang **All Time** (semua waktu).

## Membaca heatmap

Profil, tata letak, dan rentang tanggal yang dipilih berlaku untuk peta keyboard yang sama. Pilihan tata letak ANSI mencakup **65%**, **75%**, **TKL**, **96%**, dan **Full-Size**.

| Penanda pada tombol | Arti |
| --- | --- |
| Warna biru dan angka | Jumlah penekanan dalam periode yang dipilih. Semakin terang warna birunya, semakin sering tombol digunakan dibandingkan tombol yang paling sering dipakai pada tata letak yang tampil. |
| Garis merah muda | Aplikasi memblokir chatter pada tombol ini selama periode yang dipilih. |
| Titik kuning | Auto-Detect punya saran debounce yang belum diterapkan. |

Arahkan kursor ke tombol untuk melihat jumlah tekanan dan blokir secara tepat. Klik tombol untuk melihat pengaturan debounce, persentase yang diblokir, dan histogram jeda yang tersimpan. **Live Chatter Tester** menampilkan jeda terbaru hingga 120 ms pada tombol yang sama, beserta hasilnya. Histogram mencakup semua jeda yang tersimpan untuk tombol dan profil tersebut.

## Menyetel debounce tombol

1. Uji tombol yang dicurigai di kolom teks kosong. Tekan sekali setiap kali dan perhatikan apakah muncul karakter ganda.
2. Terapkan saran dari **Auto-Detect Assistant** atau atur debounce tombol dengan penggeser **0–120 ms**.
3. Kembali mengetik seperti biasa. Pastikan karakter ganda berkurang dan dua tekanan yang disengaja tetap terbaca.

Jika nilainya di atas 0 ms, KeyGuard akan memblokir tekanan baru yang terjadi dalam jangka waktu tersebut setelah pelepasan tombol terakhir yang diterima. Tekanan pertama dan pengulangan otomatis saat tombol ditahan tetap diteruskan. Untuk game, biarkan tombol yang normal pada 0 ms dan gunakan nilai efektif terendah pada tombol yang mengalami chatter agar tekanan ulang yang cepat tetap terbaca.

Auto-Detect memakai data dari sesi sebelumnya dan memerlukan minimal lima jeda yang masing-masing tidak melebihi 35 ms. Jika uji tekan cepat mengubah saran, pilih **Reset Auto-Detect** agar saran untuk tombol tersebut pada profil aktif memakai sampel baru. Riwayat tekanan, histogram, dan nilai debounce yang sudah diterapkan tetap tersimpan.

Jika tekanan tunggal masih sesekali luput saat diuji di Notepad lokal dengan KeyGuard dijeda, periksa titik aktuasi atau switch tombol. KeyGuard hanya bisa menyaring input yang diterima Windows.

## Profil dan data lokal

- Gunakan pemilih profil untuk beralih antara **Typing**, **Gaming**, dan profil yang Anda buat di Settings.
- **Settings → Profiles → Export active profile** menyimpan tata letak dan pengaturan debounce ke JSON. Mengimpor file ini akan membuat profil baru di PC tujuan.
- **Export report** menyimpan ringkasan JSON atau CSV untuk profil dan rentang tanggal yang aktif.
- KeyGuard menyimpan jumlah tekanan dan jeda per tombol secara lokal. Daftar aktivitas langsung dimulai dari awal setiap sesi.

| File di `%LOCALAPPDATA%\KeyGuardLab` | Isi |
| --- | --- |
| `settings.json` | Profil, debounce per tombol, preferensi aplikasi, dan posisi jendela |
| `health.db` | Jumlah tekanan, chatter yang diblokir, dan jumlah sampel jeda yang tersimpan |

Proses build ulang dan pencopotan aplikasi tetap menyimpan kedua file tersebut.

## Integrasi Windows

- **Start with Windows** membuka KeyGuard dalam keadaan diminimalkan di taskbar dan mengaktifkan filter dengan profil yang tersimpan.
- **Minimize to tray** menyembunyikan jendela sementara filter tetap bekerja. Dari menu tray, Anda bisa membuka kembali jendela, mengganti profil, menjeda filter, atau keluar. Membuka pintasan saat aplikasi berjalan akan menampilkan jendela yang sudah terbuka.
- **Game Auto-Bypass** menjeda filter dan pencatatan ketika salah satu game dalam daftar sedang aktif. Daftarnya dapat diubah di Settings.
- **Ctrl+Alt+Shift+F10** adalah pintasan untuk menghentikan filter dalam keadaan darurat.
- **Highlight key presses on the heatmap** di Settings mengatur apakah penekanan tombol langsung disorot di heatmap.

### Remote Desktop

Jalankan KeyGuard pada PC tempat keyboard terhubung. Untuk klien Windows klasik (`mstsc.exe`), aktifkan **Settings → Remote Desktop → Re-arm filter for Remote Desktop Connection**. Untuk mengecek filter, ketik di kolom tes dalam sesi remote dan bandingkan hasilnya dengan **Live Chatter Tester** di PC lokal. Mode layar penuh dengan Alt+Tab yang diarahkan ke sesi remote telah diuji pada klien klasik. Klien lain dapat menangani input keyboard secara berbeda.

### Overlay keyboard dan OBS

Aktifkan **Settings → Keyboard overlay → Show keyboard overlay**, atau nyalakan dari menu tray. Overlay menampilkan tombol yang ditahan dan tekanan singkat. Anda dapat mengatur opasitas, ukuran, dan sudut tampilnya.

- **Display Capture.** Biarkan **Solid background for recording** nonaktif agar OBS menangkap overlay transparan seperti yang tampil di layar.
- **Game Capture.** Aktifkan **Solid background for recording**, tambahkan **KeyGuard Keyboard Overlay** sebagai sumber **Window Capture** di atas sumber game, lalu gunakan filter **Color Key** untuk warna magenta (`#FF00FF`). Atur opasitas rekaman di OBS.

Overlay tetap dapat menampilkan tekanan saat filter dijeda atau saat Auto-Bypass aktif. Tekanan tersebut tidak masuk ke statistik yang tersimpan.

## Build dan buat penginstal

Pasang .NET 10 SDK yang sesuai dengan [global.json](global.json), lalu jalankan build dan pengujian dari folder utama repositori.

```powershell
dotnet build KeyGuardLab.sln -c Release
dotnet test --solution KeyGuardLab.sln --configuration Release --no-build
```

Untuk membuat EXE Windows x64 mandiri, klik dua kali [publish.bat](publish.bat) atau jalankan dengan `--no-pause`. Skrip membangun versi baru, menutup aplikasi yang sedang berjalan dari lokasi hasil publish melalui proses keluar normal, lalu memperbarui **KeyGuard Lab.lnk**. Jika versi lama belum bisa menerima permintaan keluar, pilih **Exit** dari menu tray sekali. EXE tersedia di `src/KeyGuard.App/bin/Release/net10.0-windows/win-x64/phase3-publish` dan dapat berjalan tanpa pemasangan .NET terpisah.

Untuk membuat penginstal per pengguna, pasang [Inno Setup](https://jrsoftware.org/inno-setup/downloads) pada PC build, lalu jalankan skrip penginstal. Tambahkan `-InnoCompiler` dengan jalur lengkap ke `ISCC.exe` jika program tersebut tidak ada di `PATH`.

```powershell
.\installer\build-installer.ps1 -Version 0.1.1-alpha.1
```

EXE penginstal dibuat di `installer/bin`. Penginstal menambahkan pintasan ke menu Start. Aplikasi dapat dicopot dari Settings di Windows.

| Proyek | Fungsi |
| --- | --- |
| [KeyGuard.Core](src/KeyGuard.Core/) | Mesin debounce, hook keyboard Windows, pemantau aplikasi aktif, dan telemetri |
| [KeyGuard.App](src/KeyGuard.App/) | Dasbor WPF, overlay, tray, profil JSON, dan riwayat SQLite |
| [KeyGuard.Tests](tests/KeyGuard.Tests/) | Pengujian xUnit untuk filter, telemetri, profil, dan aturan aplikasi aktif |
