import { Component, ChangeDetectionStrategy } from '@angular/core';


@Component({
  selector: 'app-workflow',
  standalone: true,
  imports: [],
  template: `
    <div class="workflow-container">
      <h1>Workflow & Approvals</h1>
      <p>Manage document approval workflows and track pending requests.</p>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: [`
    .workflow-container {
      padding: 1.5rem;

      h1 {
        font-size: 1.5rem;
        font-weight: 600;
        margin-bottom: 0.5rem;
      }

      p {
        color: #64748b;
      }
    }
  `],
})
export class WorkflowComponent {}
