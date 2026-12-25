import html2pdf from "html2pdf.js";

function pdfOptions(filename: string) {
  return {
    margin: [14, 14, 16, 14],
    filename,
    image: { type: "jpeg", quality: 0.96 },
    html2canvas: { scale: 2, useCORS: true, backgroundColor: "#ffffff" },
    jsPDF: { unit: "mm", format: "a4", orientation: "portrait" },
    pagebreak: { mode: ["css", "legacy"] }
  };
}

function pdfSheet(title: string, html: string) {
  const sheet = document.createElement("article");
  sheet.className = "nv-pdf-export";
  const heading = document.createElement("h1");
  heading.textContent = title || window.nvT("js.untitled");
  const body = document.createElement("div");
  body.innerHTML = html || "<p></p>";
  window.noteValutEditor?.paintCode(body);
  sheet.append(heading, body);
  const safe = (title || "page").replace(/[\\/:*?"<>|]+/g, " ").trim() || "page";
  return { sheet, filename: `${safe}.pdf` };
}

async function withPdf<T>(title: string, html: string, run: (worker: { save(): Promise<void>; outputPdf(type: string): Promise<Blob> }, filename: string) => Promise<T>) {
  const { sheet, filename } = pdfSheet(title, html);
  document.body.append(sheet);
  try {
    const worker = html2pdf() as unknown as {
      set(options: Record<string, unknown>): {
        from(src: HTMLElement): { save(): Promise<void>; outputPdf(type: string): Promise<Blob> };
      };
    };
    return await run(worker.set(pdfOptions(filename)).from(sheet), filename);
  } finally {
    sheet.remove();
  }
}

window.noteValutPdf = {
  exportPdf(title: string, html: string) {
    return withPdf(title, html, (worker) => worker.save());
  },
  async exportPdfBytes(title: string, html: string) {
    const blob = await withPdf(title, html, (worker) => worker.outputPdf("blob"));
    const bytes = new Uint8Array(await blob.arrayBuffer());
    let binary = "";
    const chunk = 0x8000;
    for (let index = 0; index < bytes.length; index += chunk) {
      binary += String.fromCharCode(...bytes.subarray(index, index + chunk));
    }
    return btoa(binary);
  }
};
