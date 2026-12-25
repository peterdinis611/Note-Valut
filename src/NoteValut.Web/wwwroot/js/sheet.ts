import * as XLSX from "xlsx";

window.noteValutSheet = {
  read(buffer: ArrayBuffer) {
    const workbook = XLSX.read(buffer, { type: "array" });
    return workbook.SheetNames.map((name) => ({
      name,
      rows: XLSX.utils.sheet_to_json<string[]>(workbook.Sheets[name], { header: 1, raw: false, defval: "" })
    }));
  }
};
