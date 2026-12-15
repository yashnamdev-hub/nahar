import { Component, ElementRef, OnInit, ViewChild, output, signal, ChangeDetectionStrategy } from '@angular/core';


@Component({
  selector: 'app-captcha',
  standalone: true,
  imports: [],
  template: `
    <div class="captcha-container">
      <canvas #captchaCanvas width="150" height="42" class="captcha-canvas"></canvas>
      <button type="button" (click)="generate()" class="btn-refresh" title="Refresh CAPTCHA">
        <svg xmlns="http://www.w3.org/2000/svg" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
          <path d="M21.5 2v6h-6M21.34 15.57a10 10 0 1 1-.57-8.38l5.67-5.67"/>
        </svg>
      </button>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: [`
    .captcha-container {
      display: flex;
      align-items: center;
      gap: 10px;
    }
    .captcha-canvas {
      border: 1px solid #cbd5e1;
      border-radius: 6px;
      background-color: #f8fafc;
      cursor: not-allowed;
    }
    .btn-refresh {
      background: none;
      border: 1px solid #e2e8f0;
      border-radius: 6px;
      padding: 8px;
      color: #64748b;
      cursor: pointer;
      display: flex;
      align-items: center;
      justify-content: center;
      transition: all 0.15s ease;

      &:hover {
        background-color: #f1f5f9;
        color: #1e293b;
        border-color: #cbd5e1;
      }
    }
  `]
})
export class CaptchaComponent implements OnInit {
  @ViewChild('captchaCanvas', { static: true }) canvas!: ElementRef<HTMLCanvasElement>;
  
  captchaCode = output<string>();
  
  private currentCode = '';

  ngOnInit(): void {
    // Need a slight delay to ensure canvas is rendered
    setTimeout(() => {
      this.generate();
    }, 0);
  }

  generate(): void {
    const chars = '23456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz'; // Skip ambiguous characters: 0, 1, O, I, l, o
    let code = '';
    for (let i = 0; i < 6; i++) {
      code += chars.charAt(Math.floor(Math.random() * chars.length));
    }
    this.currentCode = code;
    this.drawCaptcha(code);
    this.captchaCode.emit(code);
  }

  private drawCaptcha(code: string): void {
    const canvasEl = this.canvas.nativeElement;
    const ctx = canvasEl.getContext('2d');
    if (!ctx) return;

    // Clear canvas
    ctx.clearRect(0, 0, canvasEl.width, canvasEl.height);

    // Background fill with slight noise
    ctx.fillStyle = '#f1f5f9';
    ctx.fillRect(0, 0, canvasEl.width, canvasEl.height);

    // Add some background grid lines
    ctx.strokeStyle = '#cbd5e1';
    for (let i = 0; i < 5; i++) {
      ctx.lineWidth = Math.random() * 1.5 + 0.5;
      ctx.beginPath();
      ctx.moveTo(Math.random() * canvasEl.width, Math.random() * canvasEl.height);
      ctx.lineTo(Math.random() * canvasEl.width, Math.random() * canvasEl.height);
      ctx.stroke();
    }

    // Write captcha text with random sizes and rotations
    ctx.textBaseline = 'middle';
    const step = canvasEl.width / (code.length + 1);
    
    for (let i = 0; i < code.length; i++) {
      const char = code[i];
      const fontSize = Math.floor(Math.random() * 6) + 20; // 20px - 25px
      ctx.font = `bold ${fontSize}px Courier New, monospace`;
      
      // Random color
      const colors = ['#1e293b', '#0f172a', '#3b82f6', '#10b981', '#ef4444', '#f59e0b', '#8b5cf6'];
      ctx.fillStyle = colors[Math.floor(Math.random() * colors.length)];
      
      // Random rotation
      const angle = (Math.random() * 30 - 15) * Math.PI / 180; // -15 to +15 degrees
      
      const x = (i + 1) * step - 5;
      const y = canvasEl.height / 2 + (Math.random() * 6 - 3);

      ctx.save();
      ctx.translate(x, y);
      ctx.rotate(angle);
      ctx.fillText(char, -8, 0);
      ctx.restore();
    }

    // Add some random dots for noise
    for (let i = 0; i < 30; i++) {
      ctx.fillStyle = `rgba(148, 163, 184, ${Math.random()})`;
      ctx.beginPath();
      ctx.arc(Math.random() * canvasEl.width, Math.random() * canvasEl.height, Math.random() * 2, 0, Math.PI * 2);
      ctx.fill();
    }
  }
}
