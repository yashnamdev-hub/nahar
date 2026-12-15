import { Injectable } from '@angular/core';
import { saveAs } from 'file-saver';

export interface ExportColumn {
  key: string;
  label: string;
}

export interface ExportKpi {
  label: string;
  value: string | number;
}

@Injectable({
  providedIn: 'root',
})
export class ExportService {
  /**
   * Formats any date input strictly as zero-padded DD-MM-YYYY.
   */
  formatDateDdMmYyyy(value: string | Date | null | undefined, fallback = '-'): string {
    if (value === null || value === undefined || value === '') {
      return fallback;
    }

    if (typeof value === 'string') {
      const trimmed = value.trim();
      if (!trimmed || trimmed === '-') return fallback;

      // Already DD-MM-YYYY
      const ddmmyyyy = /^(\d{2})-(\d{2})-(\d{4})$/.exec(trimmed);
      if (ddmmyyyy) return trimmed;

      // Pure date string YYYY-MM-DD (avoid timezone shift)
      const yyyymmdd = /^(\d{4})-(\d{2})-(\d{2})$/.exec(trimmed);
      if (yyyymmdd) {
        return `${yyyymmdd[3]}-${yyyymmdd[2]}-${yyyymmdd[1]}`;
      }
    }

    const parsed = value instanceof Date ? value : new Date(value);
    if (Number.isNaN(parsed.getTime())) {
      return fallback;
    }

    const dd = String(parsed.getDate()).padStart(2, '0');
    const mm = String(parsed.getMonth() + 1).padStart(2, '0');
    const yyyy = parsed.getFullYear();
    return `${dd}-${mm}-${yyyy}`;
  }

  /**
   * Normalizes user-facing Block names (replacing any legacy "Ward" terminology).
   */
  normalizeBlockLabel(value: string | null | undefined): string {
    if (!value) return '';
    return value.replace(/\bward(s?)\b/gi, (match, plural) => {
      const isUpper = match[0] === match[0].toUpperCase();
      return (isUpper ? 'Block' : 'block') + (plural || '');
    });
  }

  /**
   * Export structured data to Excel-compatible CSV with UTF-8 BOM.
   */
  exportToExcel(
    data: any[],
    fileName: string,
    columns: ExportColumn[]
  ): void {
    if (!data || data.length === 0) {
      alert('No data available to export.');
      return;
    }

    const headers = columns.map(c => this.escapeCsv(c.label)).join(',');
    const rows = data.map(item => {
      return columns
        .map(c => {
          const val = this.getNestedValue(item, c.key);
          return this.escapeCsv(val);
        })
        .join(',');
    });

    const csvContent = '\uFEFF' + [headers, ...rows].join('\r\n');
    const blob = new Blob([csvContent], { type: 'text/csv;charset=utf-8;' });
    const fullFileName = `${fileName}_${this.getTimestamp()}.csv`;
    saveAs(blob, fullFileName);
  }

  /**
   * Export formatted PDF report by generating a print-ready document window
   * with Nahar Developers branding, KPI metrics, and structured table.
   */
  exportToPdf(
    title: string,
    subtitle: string,
    data: any[],
    columns: ExportColumn[],
    kpis?: ExportKpi[]
  ): void {
    const printWindow = window.open('', '_blank', 'width=1000,height=800');
    if (!printWindow) {
      alert('Please allow popups to generate the PDF report.');
      return;
    }

    const dateStr = new Date().toLocaleDateString('en-IN', {
      day: '2-digit',
      month: 'short',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
    });

    let kpiHtml = '';
    if (kpis && kpis.length > 0) {
      kpiHtml = `
        <div class="kpi-row">
          ${kpis
            .map(
              k => `
            <div class="kpi-box">
              <div class="kpi-label">${k.label}</div>
              <div class="kpi-value">${k.value}</div>
            </div>
          `
            )
            .join('')}
        </div>
      `;
    }

    const tableHeadersHtml = columns.map(c => `<th>${c.label}</th>`).join('');
    const tableRowsHtml = data
      .map(
        (item, idx) => `
        <tr class="${idx % 2 === 0 ? 'even' : 'odd'}">
          ${columns
            .map(c => {
              const val = this.getNestedValue(item, c.key) ?? '-';
              return `<td>${this.escapeHtml(String(val))}</td>`;
            })
            .join('')}
        </tr>
      `
      )
      .join('');

    const htmlContent = `
      <!DOCTYPE html>
      <html>
      <head>
        <title>${title} - Nahar Developers DMS</title>
        <meta charset="utf-8">
        <style>
          @page {
            size: A4 landscape;
            margin: 12mm;
          }
          body {
            font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, Helvetica, Arial, sans-serif;
            color: #1e293b;
            margin: 0;
            padding: 20px;
            font-size: 11px;
            background: #fff;
          }
          .report-header {
            display: flex;
            justify-content: space-between;
            align-items: center;
            border-bottom: 2px solid #1e40af;
            padding-bottom: 12px;
            margin-bottom: 16px;
          }
          .brand-wrap {
            display: flex;
            align-items: center;
            gap: 12px;
          }
          .brand-logo {
            height: 52px;
            width: auto;
            object-fit: contain;
          }
          .brand-title {
            font-size: 18px;
            font-weight: 800;
            color: #1e40af;
            text-transform: uppercase;
            letter-spacing: 0.5px;
          }
          .brand-subtitle {
            font-size: 12px;
            color: #475569;
            margin-top: 3px;
          }
          .meta-info {
            text-align: right;
            font-size: 10px;
            color: #64748b;
          }
          .kpi-row {
            display: flex;
            gap: 12px;
            margin-bottom: 16px;
          }
          .kpi-box {
            flex: 1;
            padding: 10px 14px;
            background: #f8fafc;
            border: 1px solid #e2e8f0;
            border-radius: 6px;
          }
          .kpi-label {
            font-size: 9px;
            color: #64748b;
            text-transform: uppercase;
            font-weight: 700;
          }
          .kpi-value {
            font-size: 16px;
            font-weight: 800;
            color: #0f172a;
            margin-top: 2px;
          }
          table {
            width: 100%;
            border-collapse: collapse;
            margin-top: 8px;
          }
          th {
            background-color: #1e40af;
            color: #ffffff;
            font-weight: 700;
            text-align: left;
            padding: 7px 9px;
            font-size: 10px;
            text-transform: uppercase;
            letter-spacing: 0.3px;
          }
          td {
            padding: 6px 9px;
            border-bottom: 1px solid #e2e8f0;
            font-size: 10px;
          }
          tr.even { background-color: #ffffff; }
          tr.odd { background-color: #f8fafc; }
          .footer {
            margin-top: 20px;
            text-align: center;
            font-size: 9px;
            color: #94a3b8;
            border-top: 1px solid #e2e8f0;
            padding-top: 8px;
          }
          @media print {
            body { padding: 0; }
            .no-print { display: none; }
          }
        </style>
      </head>
      <body>
        <div class="report-header">
          <div class="brand-wrap">
            <img src="${window.location.origin}/assets/nahar.webp" alt="Nahar Group Logo" class="brand-logo" />
            <div>
              <div class="brand-title">Nahar Developers</div>
              <div class="brand-subtitle">${title} — ${subtitle}</div>
            </div>
          </div>
          <div class="meta-info">
            <div><strong>Generated:</strong> ${dateStr}</div>
            <div><strong>Total Records:</strong> ${data.length}</div>
          </div>
        </div>

        ${kpiHtml}

        <table>
          <thead>
            <tr>
              ${tableHeadersHtml}
            </tr>
          </thead>
          <tbody>
            ${tableRowsHtml}
          </tbody>
        </table>

        <div class="footer">
          Official Record — Nahar Developers Document Management System (DMS)
        </div>

        <script>
          window.onload = function() {
            setTimeout(function() {
              window.print();
            }, 300);
          };
        </script>
      </body>
      </html>
    `;

    printWindow.document.open();
    printWindow.document.write(htmlContent);
    printWindow.document.close();
  }

  /**
   * Export structured data to XML format for data portability and interchange (RFP Req #25).
   * Follows standard e-Governance Metadata and Data Standards (MDDS) XML format.
   */
  exportToXml(
    data: any[],
    fileName: string,
    rootElement: string = 'DocumentDataExport',
    itemElement: string = 'Item',
    columns?: ExportColumn[]
  ): void {
    if (!data || data.length === 0) {
      alert('No data available to export.');
      return;
    }

    const timestamp = new Date().toISOString();
    let xml = `<?xml version="1.0" encoding="utf-8"?>\r\n`;
    xml += `<${rootElement} generatedAt="${timestamp}" organization="Nahar Developers" totalRecords="${data.length}">\r\n`;

    data.forEach(item => {
      xml += `  <${itemElement}>\r\n`;
      if (columns && columns.length > 0) {
        columns.forEach(col => {
          const val = this.getNestedValue(item, col.key) ?? '';
          const tag = this.sanitizeXmlTag(col.key.replace(/\./g, '_'));
          xml += `    <${tag}>${this.escapeXml(String(val))}</${tag}>\r\n`;
        });
      } else {
        Object.keys(item).forEach(key => {
          const val = item[key] ?? '';
          if (typeof val !== 'object') {
            const tag = this.sanitizeXmlTag(key);
            xml += `    <${tag}>${this.escapeXml(String(val))}</${tag}>\r\n`;
          }
        });
      }
      xml += `  </${itemElement}>\r\n`;
    });

    xml += `</${rootElement}>\r\n`;

    const blob = new Blob([xml], { type: 'application/xml;charset=utf-8;' });
    const fullFileName = `${fileName}_${this.getTimestamp()}.xml`;
    saveAs(blob, fullFileName);
  }

  private escapeXml(str: string): string {
    return str
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;')
      .replace(/'/g, '&apos;');
  }

  private sanitizeXmlTag(key: string): string {
    let sanitized = key.replace(/[^a-zA-Z0-9_\-]/g, '_');
    if (/^[0-9]/.test(sanitized)) {
      sanitized = '_' + sanitized;
    }
    return sanitized || 'Field';
  }

  private escapeCsv(val: any): string {
    if (val === null || val === undefined) return '""';
    const str = String(val).replace(/"/g, '""');
    return `"${str}"`;
  }

  private escapeHtml(str: string): string {
    return str
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;')
      .replace(/'/g, '&#039;');
  }

  private getNestedValue(obj: any, path: string): any {
    if (!obj || !path) return '';
    return path.split('.').reduce((acc, part) => acc && acc[part], obj) ?? '';
  }

  private getTimestamp(): string {
    const now = new Date();
    const pad = (n: number) => n.toString().padStart(2, '0');
    return `${now.getFullYear()}${pad(now.getMonth() + 1)}${pad(now.getDate())}_${pad(now.getHours())}${pad(now.getMinutes())}`;
  }
}
