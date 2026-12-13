import { Component, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { CommonModule } from '@angular/common';
import { CopilotService, CoPilotResult, RagAnswer } from './copilot.service';

const SAMPLES = {
  good: `:20:REF202611050001\r\n:32A:251105USD100000\r\n:50:/IN01234567890\r\nNAME: RELIANCE INDUSTRIES\r\n:57:/US03845678901\r\nJPMORGAN CHASE N.A., NEW YORK\r\n:59:/US5566778899\r\nACME GLOBAL TRADING INC\r\n:71A:SHA`,
  bad: `:20:BADREF\r\n:32A:251103EUR0\r\n:50:NO ACCOUNT, ONLY NAME\r\n:57:UNKNOWN BANK`,
};

@Component({
  selector: 'app-root',
  imports: [ FormsModule, CommonModule],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {
  input = signal<string>(SAMPLES.good);
  loading = signal<boolean>(false);
  error = signal<string>('');
  result = signal<CoPilotResult | null>(null);

  // RAG "ask the spec"
  question = signal<string>('');
  asking = signal<boolean>(false);
  ragAnswer = signal<RagAnswer | null>(null);
  ragError = signal<string>('');

  constructor(private copilot: CopilotService) {
    this.run();
  }

  loadSample(key: 'good' | 'bad') {
    this.input.set(SAMPLES[key]);
    this.run();
  }

  run() {
    this.loading.set(true);
    this.error.set('');
    this.copilot.translate(this.input()).subscribe({
      next: (r) => {
        this.result.set(r);
        this.loading.set(false);
      },
      error: (e) => {
        this.error.set('API call failed — is the docker-compose stack running? (' + (e.status ?? 'network') + ')');
        this.loading.set(false);
      },
    });
  }

  askSpec() {
    if (!this.question()) return;
    this.asking.set(true);
    this.ragError.set('');
    this.ragAnswer.set(null);
    this.copilot.askRag(this.question()).subscribe({
      next: (r) => {
        this.ragAnswer.set(r);
        this.asking.set(false);
      },
      error: (e) => {
        this.ragError.set('RAG call failed — is RAG configured (OPENROUTER_API_KEY + CHROMA) and Chroma running? (' + (e.status ?? 'network') + ')');
        this.asking.set(false);
      },
    });
  }
}