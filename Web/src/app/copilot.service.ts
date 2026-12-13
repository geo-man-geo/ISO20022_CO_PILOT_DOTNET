import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

export interface Pacs008 {
  msgId: string;
  creDtTm: string;
  nbOfTxs: number;
  intrBkSttlmAmt: number;
  sttlmMtd: string;
  ccy: string;
  dbtr: string;
  dbtrAcct: string;
  cdtr: string;
  cdtrAcct: string;
  cdtrBIC: string;
  cdtrBankName: string;
}

export interface CoPilotResult {
  completeness: number;
  issues: string[];
  mapped: Pacs008;
  explainer: string;
}

export interface RagAnswer {
  answer: string;
  context: string[];
}

@Injectable({ providedIn: 'root' })
export class CopilotService {
  // In Docker compose, API is exposed on host port 8080.
  private apiUrl = 'http://localhost:8080/api/copilot';
  private ragUrl = 'http://localhost:8080/api/rag';

  constructor(private http: HttpClient) {}

  translate(mt103: string): Observable<CoPilotResult> {
    return this.http.post<CoPilotResult>(`${this.apiUrl}/translate`, { mt103 });
  }

  health(): Observable<{ status: string }> {
    return this.http.get<{ status: string }>(`${this.apiUrl}/health`);
  }

  askRag(question: string, topK = 5): Observable<RagAnswer> {
    return this.http.post<RagAnswer>(`${this.ragUrl}/ask`, { question, topK });
  }
}