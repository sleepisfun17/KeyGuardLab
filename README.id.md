# KeyGuard Lab

[English](README.md) · **Bahasa Indonesia**

**Windows x64**

Pernah tekan **S** sekali tapi yang keluar malah dua? Itu namanya *chatter*, biasanya karena switch keyboard mulai bermasalah. KeyGuard Lab bantu kamu cari tombol yang chatter, lihat tombol mana yang paling sering dipakai, dan atur filter (debounce) untuk tiap tombol. Kalau keyboard kamu hot-swappable, heatmap-nya juga bisa bantu cari tombol yang jarang dipakai untuk tukar switch.

[**Download installer Windows x64**](https://github.com/sleepisfun17/KeyGuardLab/releases/download/v0.5.1/KeyGuardLab-0.5.1-win-x64-setup.exe) · [Lihat rilis v0.5.1](https://github.com/sleepisfun17/KeyGuardLab/releases/tag/v0.5.1)

![Tampilan KeyGuard Lab dengan slider Default debounce, heatmap keyboard, tanda chatter, dan detail tombol N](docs/images/keyguard-dashboard.png)

*Screenshot ini pakai data contoh.*

## Cara mulai

Download installer di atas, jalankan file `.exe`-nya, lalu buka **KeyGuard Lab** dari menu Start. Kamu tidak perlu install .NET lagi, sudah termasuk di installer.

Begitu dibuka, filter langsung jalan pakai profil terakhir. Profil bawaan mulai dari **0 ms** di semua tombol, jadi kamu bisa kumpulkan data dulu sebelum mulai blokir chatter. Rentang waktu awalnya **All Time**.

## Cara baca heatmap

Pilih layout yang cocok dengan keyboard kamu: **65%**, **75%**, **TKL**, **96%**, atau **Full-Size**. Angka dan warnanya ikut berubah sesuai profil dan rentang waktu yang dipilih.

- **Warna biru dan angka** = seberapa sering tombol itu ditekan. Makin terang, makin sering.
- **Sisi kiri hijau mint** = KeyGuard pernah blokir chatter di tombol itu dalam rentang waktu yang dipilih.
- **Segitiga merah** = tombol ini dicurigai chatter: ada tekan ulang dalam 20 ms setelah dilepas yang tidak tertahan debounce tombol itu sekarang. Datanya dari semua riwayat, dan tandanya hilang kalau debounce-nya sudah cukup atau kamu klik **Reset Auto-Detect**.
- **Kilatan hijau mint** = chatter di tombol itu baru saja diblokir. Tekanan biasa menyala putih. Butuh **Highlight key presses on the heatmap** menyala; overlay di desktop juga ikut berkedip.
- **Titik kuning** = ada saran debounce yang belum kamu pakai.
- **Sudut ungu** = debounce tombol itu lebih dari 0 ms di profil yang aktif.
- **Dua panah kecil** = switch-nya pernah ditukar atau diganti, jadi hitungannya mulai dari waktu itu. Arahkan kursor untuk lihat kapan dan dari tombol mana.

Arahkan kursor ke tombol untuk lihat angka pastinya, termasuk nilai debounce-nya. Klik tombol untuk buka **Key Inspector**, isinya jumlah tekan, jumlah yang diblokir, **Bounce rate** (persentase chatter, baik yang diblokir maupun yang masih lolos), dan grafik jeda tombol itu dari semua riwayat di profil ini. *Jeda* di sini artinya jarak waktu dari tombol dilepas sampai ditekan lagi. Untuk lihat yang terbaru, **Live Chatter Tester** menampilkan jeda sampai 120 ms dengan status **Passed** atau **Blocked**.

Tombol di heatmap ikut menyala waktu kamu mengetik. Kalau mengganggu, matikan **Highlight key presses on the heatmap** di Settings.

## Peringkat tombol

Tab **Ranking** menampilkan tombol yang chatter atau punya debounce, mulai dari yang paling parah. **Blocked** = yang sudah diblokir KeyGuard dalam rentang waktu yang dipilih. **Gets through** = tekan ulang dalam 20 ms yang tidak tertahan debounce sekarang; kalau cuma satu atau dua di tombol yang sering dipakai, bisa jadi itu ketukan cepat biasa. Klik judul kolom untuk mengurutkan, klik baris untuk buka tombolnya di Key Inspector, atau klik **Apply** untuk pakai sarannya. **Apply all suggestions** menampilkan dulu semua perubahannya sebelum diterapkan.

Versi 0.1.5 ke bawah tidak menyimpan tanggal untuk tekan ulang yang lolos, jadi data lamanya cuma muncul di **All Time**.

## Atur debounce

1. Buka Notepad, lalu tekan tombol yang bermasalah satu-satu. Perhatikan apakah sekali tekan keluar dua huruf.
2. Atur **Default debounce** untuk satu profil di dashboard (atau di **Settings → Profiles**) kalau banyak tombol yang chatter, atau di **Key Inspector** klik **Apply suggestion** / geser debounce per tombol antara **0 sampai 120 ms**.
3. Coba ketik seperti biasa. Cek apakah huruf dobelnya hilang, tapi tekan dua kali yang memang disengaja masih masuk.

Contohnya, kalau S diset **40 ms**, tekanan S berikutnya diblokir kalau datang kurang dari 40 ms setelah S dilepas. Tekanan pertama tetap masuk, begitu juga huruf yang berulang waktu tombol ditahan. Kalau tombol chatter pas ditekan lalu tetap ditahan, KeyGuard menekannya lagi secara otomatis: Ctrl, Shift, dan Alt begitu jeda debounce selesai, tombol lain setelah jeda repeat Windows supaya ketukan biasa tidak jadi dobel. Untuk gaming, biarkan tombol yang normal di **0 ms**, dan untuk tombol yang chatter pakai nilai sekecil mungkin yang masih bisa menahan chatter-nya, supaya tekan cepat tetap kebaca.

**Auto-Detect Assistant** baru kasih saran kalau tombol tertekan lagi dalam 10 ms setelah dilepas, minimal lima kali dan minimal sekali per 1.000 tekan. Ketukan ganda yang cepat tidak dihitung karena jari tidak secepat itu. Kalau debounce sudah aktif, nilai yang lebih besar (maksimal 24 ms) baru disarankan kalau ada minimal tiga tekan ulang dalam 20 ms yang masih lolos. Habis membersihkan switch, klik **Reset Auto-Detect** supaya saran berikutnya mulai dari data baru. Riwayat tombol, grafik, dan nilai debounce-nya tidak ikut terhapus.

### Menukar atau mengganti switch

Mau tahu yang rusak switch-nya atau soketnya? Tukar switch tombol yang chatter dengan switch dari tombol yang jarang dipakai. Untuk tombol yang chatter-nya jelas (minimal 10 kali dan 1% dari tekanannya), Key Inspector menyarankan sampai tiga tombol yang jarang dipakai, tidak chatter, dan aman ditekan berkali-kali. Setelah ditukar, klik **I swapped them**, atau **Switch changed…** kalau pakai tombol lain atau switch baru. Cek waktu penukarannya, dan biarkan **Move the debounce with the switch** tetap tercentang. Hitungan kedua tombol mulai dari nol di semua profil, dan angka lamanya tetap ada di **Switch history** untuk dibandingkan. Pakai kedua tombol sampai tekanannya cukup: 100 kali, atau lebih kalau chatter-nya jarang muncul. Setelah itu KeyGuard kasih tahu hasilnya. Kalau chatter-nya pindah ke tombol satunya, berarti switch-nya yang rusak. Kalau tetap di tombol awal, cek soket atau solderannya.

Kartu total di atas tetap menghitung semua tekanan. Grafik jeda tidak menyimpan tanggal, jadi mulai dari saat perubahannya kamu catat. **Undo last change** menggabungkan lagi hitungannya.

Kalau tombol masih kadang tidak kebaca walaupun KeyGuard sedang di-pause, masalahnya ada di switch atau keyboard-nya, bukan di filter. KeyGuard cuma bisa menyaring input yang memang sampai ke Windows.

## Profil dan data

Pakai profil **Typing** untuk kerja dan **Gaming** untuk main, atau bikin profil sendiri di Settings. Profil yang sedang aktif juga bisa diganti nama atau dihapus dari **Settings → Profiles**. Waktu menghapus, kamu bisa pilih mau simpan riwayatnya atau ikut dihapus.

Untuk pindahkan pengaturan ke PC lain, pakai **Settings → Profiles → Export active profile**, lalu **Import profile** di PC tujuan. Untuk simpan statistik, pakai **Export report** dan pilih JSON atau CSV. Peringkat tombolnya ikut tersimpan.

Semua data disimpan di `%LOCALAPPDATA%\KeyGuardLab`. `settings.json` berisi profil, pengaturan aplikasi, dan ukuran tampilan, sedangkan `health.db` berisi jumlah tekan, chatter yang diblokir, dan data jeda. File-file ini tidak hilang walaupun kamu build ulang atau uninstall aplikasinya. Error dan crash dicatat di `keyguard.log` (maksimal sekitar 512 KB bersama `keyguard.log.old`). Log ini bisa berisi path file dengan nama user Windows kamu, jadi cek dulu sebelum dilampirkan ke laporan bug.

## Startup, tray, dan game

- **Start with Windows** membuka KeyGuard otomatis waktu kamu login. Jendelanya langsung minimize ke taskbar dan filternya sudah jalan.
- **Minimize to tray when closing or minimizing** menyembunyikan jendela ke tray, tapi filternya tetap jalan. Pertama kali, notifikasi Windows akan memberi tahu. Dari ikon tray kamu bisa buka jendela lagi, ganti profil, pause filter, atau pilih **Exit**.
- Titik di ikon tray dan di samping tulisan status menunjukkan kondisi filter: **hijau** berarti jalan, **kuning** berarti bypass, menunggu, atau cuma mencatat karena semua tombol masih 0 ms, **abu-abu** berarti di-pause. Arahkan kursor ke ikon tray untuk lihat profil dan jumlah tombol yang dilindungi. Tombol di 0 ms tidak pernah difilter.
- **Game Auto-Bypass** otomatis mematikan filter dan berhenti mencatat selama game yang ada di daftar sedang dibuka. Daftar game-nya bisa diubah di Settings.
- Kalau ada apa-apa, tekan **Ctrl+Alt+Shift+F10** untuk langsung mematikan filter.

### Kalau pakai Remote Desktop

Jalankan KeyGuard di PC yang tersambung langsung ke keyboard kamu. Kalau pakai Remote Desktop Connection bawaan Windows (`mstsc.exe`), nyalakan **Settings → Remote Desktop → Re-arm filter for Remote Desktop Connection**. Untuk ngecek, ketik di Notepad di PC remote, lalu bandingkan dengan **Live Chatter Tester** di PC kamu. Mode layar penuh dan Alt+Tab di sisi remote sudah dites dengan aplikasi Remote Desktop bawaan Windows.

### Overlay untuk OBS

Nyalakan **Show keyboard overlay** di Settings atau dari tray. Overlay ini menampilkan tombol yang sedang kamu tekan, dan ukuran, transparansi, serta posisinya bisa diatur.

- **Display Capture.** Biarkan **Solid background for recording** mati supaya overlay tetap transparan.
- **Game Capture.** Nyalakan **Solid background for recording**. Tambahkan **KeyGuard Keyboard Overlay** sebagai source **Window Capture** di atas source game, lalu tambahkan filter **Color Key** dengan warna magenta (`#FF00FF`).

Overlay tetap menampilkan tombol walaupun filter sedang di-pause atau Auto-Bypass sedang aktif, tapi tekanan selama itu tidak dicatat ke riwayat.

## Update

KeyGuard Lab mengecek GitHub Releases beberapa detik setelah dibuka, lalu sekali sehari. Kalau ada versi baru, muncul banner di dashboard.

- **Install** (hanya untuk versi yang di-install) minta konfirmasi dulu, lalu mengunduh installer dengan progress bar dan tombol **Cancel**. Setelah mengecek ukuran dan checksum SHA-256 (kalau GitHub menyediakannya), KeyGuard ditutup, di-install diam-diam, dan dibuka lagi. Versi portable menampilkan **View release** yang membuka halaman rilis.
- **Skip** menyembunyikan versi itu. Di **Settings → Updates** kamu bisa mematikan cek otomatis, memilih ikut atau tidak rilis pra-rilis, dan menekan **Check for updates**.
- Installer belum ditandatangani (code signing), jadi Windows SmartScreen bisa memberi peringatan kalau kamu menjalankannya manual.

## Build sendiri

Install .NET 10 SDK yang sesuai dengan [global.json](global.json), lalu jalankan perintah ini dari folder repo.

```powershell
dotnet build KeyGuardLab.sln -c Release
dotnet test --solution KeyGuardLab.sln --configuration Release --no-build
```

Klik dua kali [publish.bat](publish.bat) untuk bikin EXE dan memperbarui shortcut **KeyGuard Lab.lnk** di folder utama. Kalau build-nya berhasil, skrip ini menutup KeyGuard yang sedang jalan dengan aman sebelum mengganti EXE-nya. Kalau versi lamamu tidak bisa ditutup otomatis, pilih **Exit** dari tray sekali saja.

Untuk bikin installer, install [Inno Setup](https://jrsoftware.org/inno-setup/downloads) di PC yang dipakai untuk build, lalu jalankan perintah ini. Kalau `ISCC.exe` belum ada di `PATH`, tambahkan `-InnoCompiler` dengan lokasi lengkap `ISCC.exe`.

```powershell
.\installer\build-installer.ps1 -Version 0.5.1
```

Hasil installer-nya ada di `installer/bin`. Kode filternya ada di [KeyGuard.Core](src/KeyGuard.Core/), tampilan dan penyimpanan datanya di [KeyGuard.App](src/KeyGuard.App/), dan test-nya di [KeyGuard.Tests](tests/KeyGuard.Tests/).

## Lisensi

Kode KeyGuard Lab memakai [Lisensi MIT](LICENSE). Library pihak ketiga tetap mengikuti lisensinya masing-masing.
