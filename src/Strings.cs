using System.Collections.Generic;

namespace TidyUp
{
    // All visible text lives here: key, Thai, English.
    public static class L
    {
        public static string Lang = "th";
        static readonly Dictionary<string, string[]> S = new Dictionary<string, string[]>();
        public static IEnumerable<string> Keys { get { return S.Keys; } }
        public static string[] Pair(string key) { return S[key]; }

        public static string T(string key)
        {
            string[] v;
            return S.TryGetValue(key, out v) ? v[Lang == "en" ? 1 : 0] : key;
        }
        public static string F(string key, params object[] args) { return string.Format(T(key), args); }
        static void A(string key, string th, string en) { S.Add(key, new[] { th, en }); }

        static L()
        {
            A("app", "TidyUp เก็บกวาดเครื่อง", "TidyUp");
            A("scan", "สแกนเครื่อง", "Scan this PC");
            A("rescan", "สแกนใหม่", "Scan again");
            A("stop", "หยุด", "Stop");
            A("asadmin", "เปิดแบบผู้ดูแลระบบ", "Restart as administrator");
            A("asadmin.tip", "ต้องใช้สิทธิ์นี้เพื่อลบรายการใน Program Files, ProgramData และ Windows", "Needed to remove items in Program Files, ProgramData and Windows");

            A("nav.Junk", "ไฟล์ขยะ", "Junk files");
            A("nav.Leftover", "ของตกค้างจากโปรแกรม", "Program leftovers");
            A("nav.Unused", "ไฟล์ที่ไม่ได้ใช้", "Unused files");
            A("nav.count", "{0} รายการ · {1}", "{0} items · {1}");
            A("nav.none", "ยังไม่ได้สแกน", "Not scanned yet");

            A("desc.Junk", "ไฟล์ชั่วคราวและแคชที่ Windows กับโปรแกรมสร้างใหม่ได้เอง รายการที่ปลอดภัยถูกเลือกไว้ให้แล้ว ส่วนนี้ลบถาวร",
                "Temporary files and caches that Windows and your programs can rebuild. Safe items are already selected. These are deleted permanently.");
            A("desc.Leftover", "โฟลเดอร์และทางลัดที่ไม่พบโปรแกรมเจ้าของในเครื่อง เป็นการเทียบจากชื่อ จึงควรดูก่อนเลือก รายการที่ลบจะไปอยู่ในถังขยะ",
                "Folders and shortcuts with no matching program on this PC. Matching is by name, so look before you select. Removed items go to the Recycle Bin.");
            A("desc.Unused", "ไฟล์ขนาดใหญ่ที่ไม่ได้เปิดหรือแก้ไขมานาน เลือกเฉพาะที่แน่ใจว่าไม่ใช้แล้ว รายการที่ลบจะไปอยู่ในถังขยะ",
                "Large files not opened or changed in a long time. Select only what you no longer need. Removed items go to the Recycle Bin.");

            A("opt.age", "ไม่ได้ใช้นานกว่า", "Not used for");
            A("opt.size", "ขนาดตั้งแต่", "At least");
            A("opt.90", "3 เดือน", "3 months"); A("opt.180", "6 เดือน", "6 months");
            A("opt.365", "1 ปี", "1 year"); A("opt.730", "2 ปี", "2 years");
            A("opt.add", "เพิ่มโฟลเดอร์…", "Add folder…");
            A("opt.addtitle", "เลือกโฟลเดอร์ที่จะค้นหาไฟล์ที่ไม่ได้ใช้", "Choose a folder to search for unused files");
            A("opt.find", "ค้นหา", "Search");
            A("opt.folders", "ค้นหาใน: {0}", "Searching in: {0}");

            A("col.name", "รายการ", "Item"); A("col.size", "ขนาด", "Size"); A("col.last", "ใช้ล่าสุด", "Last used");
            A("col.level", "คำแนะนำ", "Advice"); A("col.note", "เหตุผล", "Why");
            A("selectall", "เลือกทั้งหมดในหน้านี้", "Select everything on this page");
            A("open", "เปิดดูตำแหน่ง", "Show in File Explorer");

            A("level.Safe", "ลบได้", "Safe to delete");
            A("level.Likely", "น่าจะตกค้าง", "Likely leftover");
            A("level.Check", "ดูก่อนลบ", "Check first");

            A("empty.before", "กด “สแกนเครื่อง” เพื่อเริ่ม การสแกนไม่ลบอะไร", "Press “Scan this PC” to start. Scanning never deletes anything.");
            A("empty.scanning", "กำลังสแกน…", "Scanning…");
            A("empty.after", "ไม่พบรายการในหมวดนี้", "Nothing found in this category");

            A("scan.installed", "กำลังอ่านรายชื่อโปรแกรมที่ติดตั้งอยู่…", "Reading the list of installed programs…");
            A("scan.done", "สแกนเสร็จแล้ว พบ {0} รายการ รวม {1}", "Scan finished. {0} items found, {1} in total.");
            A("scan.stopped", "หยุดสแกนแล้ว ผลที่แสดงยังไม่ครบ", "Scan stopped. Results are incomplete.");
            A("scan.failed", "สแกนไม่สำเร็จ: {0}", "Scan failed: {0}");

            A("sel", "เลือกไว้ {0} รายการ · {1}", "{0} selected · {1}");
            A("clean", "ลบรายการที่เลือก", "Delete selected");
            A("cancel", "ยกเลิก", "Cancel");
            A("ok", "ปิด", "Close");

            A("confirm.title", "ลบ {0} รายการ รวม {1} ใช่ไหม", "Delete {0} items, {1} in total?");
            A("confirm.recycle", "{0} รายการ ({1}) จะย้ายไปถังขยะ กู้คืนได้ และจะได้พื้นที่คืนเมื่อล้างถังขยะ",
                "{0} items ({1}) will move to the Recycle Bin. You can restore them. Space is freed once you empty the bin.");
            A("confirm.forever", "{0} รายการ ({1}) จะถูกลบถาวร กู้คืนไม่ได้", "{0} items ({1}) will be deleted permanently and cannot be restored.");
            A("confirm.bin", "รวมถึงการล้างถังขยะ: ของทุกอย่างที่อยู่ในถังขยะตอนนี้จะหายไปถาวร", "This includes emptying the Recycle Bin: everything in it now will be gone for good.");
            A("confirm.check", "มี {0} รายการที่แนะนำให้ดูก่อนลบ เช่น อาจมีเซฟเกมหรือไฟล์ส่วนตัว", "{0} items are marked “Check first”. They may hold saved games or personal files.");
            A("cleaning", "กำลังลบ {0}/{1}: {2}", "Deleting {0}/{1}: {2}");

            A("done.title", "ลบเสร็จแล้ว", "Finished");
            A("done.freed", "ได้พื้นที่คืน {0}", "{0} freed");
            A("done.recycled", "ย้ายไปถังขยะ {0} (ได้พื้นที่คืนเมื่อล้างถังขยะ)", "{0} moved to the Recycle Bin (freed once you empty it)");
            A("done.problems", "ลบไม่ได้หรือลบได้บางส่วน {0} รายการ:", "{0} items could not be fully deleted:");
            A("done.more", "และอีก {0} รายการ", "and {0} more");

            A("err.failed", "ลบไม่สำเร็จ", "could not be deleted");
            A("err.unsafe", "ข้าม เพราะอยู่นอกพื้นที่ที่อนุญาตให้ลบ", "skipped, outside the locations this app may delete from");
            A("err.running", "ปิดเบราว์เซอร์หรือโปรแกรมนี้ก่อน แล้วลองใหม่", "close the browser or program first, then try again");
            A("err.admin", "ต้องเปิดแบบผู้ดูแลระบบ", "needs administrator rights");
            A("err.gone", "ไม่มีไฟล์นี้แล้ว", "no longer exists");
            A("err.changed", "ข้าม เพราะมีการเปลี่ยนแปลงหลังสแกน", "skipped, it changed after the scan");
            A("err.inuse", "บางไฟล์กำลังถูกใช้งานหรือไม่มีสิทธิ์ลบ", "some files are in use or access was denied");
            A("err.long", "เส้นทางยาวเกินกว่าจะย้ายไปถังขยะได้", "the path is too long for the Recycle Bin");
            A("err.cancelled", "ยกเลิกแล้ว", "cancelled");

            A("note.admin", "ต้องใช้สิทธิ์ผู้ดูแลระบบ", "Needs administrator rights");
            A("note.noprogram", "ไม่พบโปรแกรมที่ตรงกับชื่อนี้", "No installed program matches this name");
            A("note.empty", "โฟลเดอร์ว่าง ไม่พบโปรแกรมเจ้าของ", "Empty folder, no matching program");
            A("note.valuable", "อาจเป็นกระเป๋าคริปโตหรือรหัสผ่าน", "May hold a crypto wallet or passwords");
            A("note.personal", "อาจมีเซฟเกมหรือไฟล์ส่วนตัว", "May hold saved games or personal files");
            A("note.hasexe", "มีไฟล์โปรแกรมอยู่ข้างใน", "Contains program files");
            A("note.incomplete", "อ่านได้ไม่ครบทุกไฟล์", "Some files could not be read");
            A("note.unclear", "ชื่อไม่ชัดว่าเป็นของโปรแกรมใด", "Name does not say which program it belongs to");
            A("note.recent", "เพิ่งมีการใช้งานใน 3 เดือนนี้", "Used within the last 3 months");
            A("note.shortcut", "ทางลัดเสีย ปลายทางหายไป: {0}", "Broken shortcut, target is gone: {0}");
            A("note.installer", "ไฟล์ติดตั้งหรือไฟล์บีบอัดเก่า", "Old installer or archive");
            A("note.old", "ไม่ได้เปิดหรือแก้ไขมานาน", "Not opened or changed in a long time");
            A("note.onedrive", "ซิงก์กับ OneDrive ลบแล้วจะหายจากคลาวด์ด้วย", "Synced with OneDrive, so it is removed from the cloud too");

            A("junk.temp", "ไฟล์ชั่วคราวของผู้ใช้", "User temporary files");
            A("junk.temp.note", "เฉพาะที่เก่ากว่า {0} วัน", "Only items older than {0} days");
            A("junk.wintemp", "ไฟล์ชั่วคราวของ Windows", "Windows temporary files");
            A("junk.wintemp.note", "เฉพาะที่เก่ากว่า {0} วัน", "Only items older than {0} days");
            A("junk.dumps", "ไฟล์บันทึกโปรแกรมค้าง", "Program crash dumps");
            A("junk.dumps.note", "ใช้เฉพาะตอนวิเคราะห์ปัญหา", "Only useful for troubleshooting");
            A("junk.wer", "รายงานข้อผิดพลาดของ Windows", "Windows error reports");
            A("junk.wer.note", "ใช้เฉพาะตอนวิเคราะห์ปัญหา", "Only useful for troubleshooting");
            A("junk.browser", "แคชเบราว์เซอร์", "Browser cache");
            A("junk.browser.note", "ไม่ลบรหัสผ่าน ประวัติ หรือคุกกี้ ต้องปิดเบราว์เซอร์ก่อน", "Keeps passwords, history and cookies. Close the browser first");
            A("junk.shader", "แคชกราฟิกของเกม", "Game graphics cache");
            A("junk.shader.note", "สร้างใหม่ได้ แต่เกมอาจกระตุกช่วงแรก", "Rebuilt automatically, but games may stutter at first");
            A("junk.dev", "แคชของ pip / npm", "pip / npm cache");
            A("junk.dev.note", "จะดาวน์โหลดใหม่เมื่อใช้ครั้งต่อไป", "Downloaded again when next needed");
            A("junk.wu", "ไฟล์ดาวน์โหลดของ Windows Update", "Windows Update downloads");
            A("junk.wu.note", "เฉพาะที่เก่ากว่า {0} วัน อย่าลบระหว่างอัปเดต", "Only items older than {0} days. Do not delete during an update");
            A("junk.bin", "ถังขยะ", "Recycle Bin");
            A("junk.bin.note", "ลบของทุกอย่างในถังขยะถาวร", "Permanently deletes everything in the bin");

            A("age.today", "วันนี้", "Today");
            A("age.days", "{0} วันก่อน", "{0} days ago");
            A("age.months", "{0} เดือนก่อน", "{0} months ago");
            A("age.years", "{0} ปีก่อน", "{0} years ago");
        }
    }
}
