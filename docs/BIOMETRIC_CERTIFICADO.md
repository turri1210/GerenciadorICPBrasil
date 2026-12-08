# Certificado HTTPS do Biometric (KitWeb)

A raiz pública `AC Desenvolvimento Certisign` veio do pacote de suporte indicado
no guia Biometric 1.2.0.2, FAQ “Certificado não seguro”. O arquivo DER
`Assets/ac-desenvolvimento-certisign.cer` é incorporado no Gerenciador para
funcionar sem rede. A mesma cópia pública pode ser servida pelo WhiteLabel,
em `/downloads/ac-desenvolvimento-certisign.cer`, após o deploy independente.

- SHA-256 do DER: `40C48D84FB0DF9D1C0C0D9B150DF4DD781AE5DB4D6EE56FEA8BD76FFF2AA6815`
- Validade da raiz termina em 04/10/2027. Não reutilize esta impressão digital
  para outro arquivo. Em caso de rotação, obtenha o pacote oficial, valide sua
  identidade e atualize o DER, a impressão digital no serviço/testes e o
  espelho do WhiteLabel juntos. Nunca inclua PFX ou chaves.
- A verificação roda ao abrir a janela do Gerenciador, uma vez por execução,
  não no instalador nem no início oculto junto com o Windows. Reutiliza a checagem
  de licença biométrica já existente: sem licença detectada, nem consulta o TLS
  nem oferece importação. Com licença, só tenta importar para o Usuário Atual
  se localhost:65468 apresentar a cadeia esperada e faltar
  confiança no emissor. O aviso do Windows não é suprimido. A importação é
  desfeita se o teste TLS normal falhar.
- Em Licença biométrica, o botão aparece habilitado para uma tentativa manual
  após falha. Com TLS válido, permanece visível e desabilitado com o texto
  “Certificado do Biometric Corrigido”.
- O teste final deve ser feito com o Biometric ativo, na própria conta da
  automação, com navegador sem exceção e uma captura autorizada. Não exige
  reemissão, mudança de associação da porta ou reinício do serviço.
