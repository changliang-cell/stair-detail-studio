#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';

export function validateStairRulesObject(rules) {
  const errors = [];
  if (!rules || typeof rules !== 'object') {
    return ['Root JSON must be an object.'];
  }
  if (typeof rules.profileName !== 'string' || !rules.profileName.trim()) {
    errors.push('profileName must be a non-empty string.');
  }
  if (!Number.isFinite(rules.expectedScale) || rules.expectedScale <= 0) {
    errors.push('expectedScale must be a positive integer.');
  }
  if (!Array.isArray(rules.planTemplatePatterns) || rules.planTemplatePatterns.length === 0) {
    errors.push('planTemplatePatterns must be a non-empty array.');
  }
  if (!Array.isArray(rules.sectionTemplatePatterns) || rules.sectionTemplatePatterns.length === 0) {
    errors.push('sectionTemplatePatterns must be a non-empty array.');
  }
  const cl = rules.codeLimits;
  if (!cl || typeof cl !== 'object') {
    errors.push('codeLimits object is required.');
  } else {
    const posNums = [
      'minWidthCm', 'minAccessibleWidthCm', 'maxRiserGeneralCm', 'minTreadGeneralCm',
      'maxRiserAccessibleCm', 'minTreadAccessibleCm', 'comfortMinCm', 'comfortMaxCm',
      'maxFlightHeightCm', 'minHeadroomCm', 'minRailingHeightCm', 'standardRailingHeightCm',
      'accessibleHandrailExtensionCm', 'defaultTurningRadiusCm'
    ];
    for (const k of posNums) {
      if (!Number.isFinite(cl[k]) || cl[k] <= 0) errors.push(`codeLimits.${k} must be > 0.`);
    }
    if (!Number.isFinite(cl.stairFinishAllowanceCm) || cl.stairFinishAllowanceCm < 0) {
      errors.push('codeLimits.stairFinishAllowanceCm must be >= 0.');
    }
    if (!Number.isFinite(cl.headroomWarningBufferCm) || cl.headroomWarningBufferCm < 0) {
      errors.push('codeLimits.headroomWarningBufferCm must be >= 0.');
    }
    if (cl.comfortMinCm >= cl.comfortMaxCm) {
      errors.push('codeLimits.comfortMinCm must be < comfortMaxCm.');
    }
    if (cl.maxRiserAccessibleCm > cl.maxRiserGeneralCm) {
      errors.push('codeLimits.maxRiserAccessibleCm should not exceed maxRiserGeneralCm.');
    }
  }

  const lc = rules.layoutConfig;
  if (!lc || typeof lc !== 'object') {
    errors.push('layoutConfig object is required.');
  } else {
    if (!Array.isArray(lc.planViewportFractions) || lc.planViewportFractions.length !== 4) {
      errors.push('layoutConfig.planViewportFractions must contain exactly 4 [fx, fy] pairs.');
    } else {
      lc.planViewportFractions.forEach((pair, idx) => {
        if (!Array.isArray(pair) || pair.length !== 2 || pair.some((x) => !Number.isFinite(x) || x <= 0 || x >= 1)) {
          errors.push(`layoutConfig.planViewportFractions[${idx}] must be [fx, fy] in (0, 1).`);
        }
      });
    }
  }
  return errors;
}

if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1'))) {
  const files = process.argv.slice(2);
  if (files.length === 0) {
    console.error('用法: node validate-rules.mjs <rule1.json> [rule2.json ...]');
    process.exit(1);
  }
  let ok = true;
  for (const f of files) {
    const raw = fs.readFileSync(f, 'utf8');
    const obj = JSON.parse(raw);
    const errs = validateStairRulesObject(obj);
    if (errs.length > 0) {
      ok = false;
      console.error(`[FAIL] ${f}:`);
      for (const e of errs) console.error(`  - ${e}`);
    } else {
      console.log(`[OK] Valid stair rules: ${f} (${obj.profileName})`);
    }
  }
  process.exit(ok ? 0 : 1);
}
