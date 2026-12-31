/*! monet.js — bundled from @material/material-color-utilities 0.2.7 (Apache-2.0, Copyright Google LLC); see monet.LICENSE.txt. Used by GeZi Mobile for Material You (Monet) color extraction. */
var GeZiMonet=(()=>{var vt=Object.defineProperty;var he=Object.getOwnPropertyDescriptor;var ue=Object.getOwnPropertyNames;var me=Object.prototype.hasOwnProperty;var fe=(e,t)=>{for(var r in t)vt(e,r,{get:t[r],enumerable:!0})},pe=(e,t,r,n)=>{if(t&&typeof t=="object"||typeof t=="function")for(let o of ue(t))!me.call(e,o)&&o!==r&&vt(e,o,{get:()=>t[o],enumerable:!(n=he(t,o))||n.enumerable});return e};var de=e=>pe(vt({},"__esModule",{value:!0}),e);var De={};fe(De,{QuantizerCelebi:()=>gt,Score:()=>Z,argbFromHex:()=>oe,hexFromArgb:()=>Wt,themeFromSourceColor:()=>ae});/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */function E(e){return e<0?-1:e===0?0:1}function nt(e,t,r){return(1-r)*e+r*t}function Kt(e,t,r){return r<e?e:r>t?t:r}function at(e,t,r){return r<e?e:r>t?t:r}function Mt(e){return e=e%360,e<0&&(e=e+360),e}function _(e){return e=e%360,e<0&&(e=e+360),e}function Zt(e,t){return _(t-e)<=180?1:-1}function kt(e,t){return 180-Math.abs(Math.abs(e-t)-180)}function ut(e,t){let r=e[0]*t[0][0]+e[1]*t[0][1]+e[2]*t[0][2],n=e[0]*t[1][0]+e[1]*t[1][1]+e[2]*t[1][2],o=e[0]*t[2][0]+e[1]*t[2][1]+e[2]*t[2][2];return[r,n,o]}/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var Qt=[[.41233895,.35762064,.18051042],[.2126,.7152,.0722],[.01932141,.11916382,.95034478]],ge=[[3.2413774792388685,-1.5376652402851851,-.49885366846268053],[-.9691452513005321,1.8758853451067872,.04156585616912061],[.05562093689691305,-.20395524564742123,1.0571799111220335]],zt=[95.047,100,108.883];function Dt(e,t,r){return(255<<24|(e&255)<<16|(t&255)<<8|r&255)>>>0}function Vt(e){let t=ot(e[0]),r=ot(e[1]),n=ot(e[2]);return Dt(t,r,n)}function te(e){return e>>24&255}function st(e){return e>>16&255}function it(e){return e>>8&255}function ct(e){return e&255}function Nt(e,t,r){let n=ge,o=n[0][0]*e+n[0][1]*t+n[0][2]*r,a=n[1][0]*e+n[1][1]*t+n[1][2]*r,s=n[2][0]*e+n[2][1]*t+n[2][2]*r,c=ot(o),h=ot(a),m=ot(s);return Dt(c,h,m)}function ye(e){let t=Q(st(e)),r=Q(it(e)),n=Q(ct(e));return ut([t,r,n],Qt)}function ee(e,t,r){let n=zt,o=(e+16)/116,a=t/500+o,s=o-r/200,c=It(a),h=It(o),m=It(s),l=c*n[0],f=h*n[1],C=m*n[2];return Nt(l,f,C)}function Ut(e){let t=Q(st(e)),r=Q(it(e)),n=Q(ct(e)),o=Qt,a=o[0][0]*t+o[0][1]*r+o[0][2]*n,s=o[1][0]*t+o[1][1]*r+o[1][2]*n,c=o[2][0]*t+o[2][1]*r+o[2][2]*n,h=zt,m=a/h[0],l=s/h[1],f=c/h[2],C=mt(m),u=mt(l),g=mt(f),d=116*u-16,b=500*(C-u),I=200*(u-g);return[d,b,I]}function re(e){let t=W(e),r=ot(t);return Dt(r,r,r)}function ft(e){let t=ye(e)[1];return 116*mt(t/100)-16}function W(e){return 100*It((e+16)/116)}function pt(e){return mt(e/100)*116-16}function Q(e){let t=e/255;return t<=.040449936?t/12.92*100:Math.pow((t+.055)/1.055,2.4)*100}function ot(e){let t=e/100,r=0;return t<=.0031308?r=t*12.92:r=1.055*Math.pow(t,1/2.4)-.055,Kt(0,255,Math.round(r*255))}function ne(){return zt}function mt(e){let t=.008856451679035631,r=24389/27;return e>t?Math.pow(e,1/3):(r*e+16)/116}function It(e){let t=.008856451679035631,r=24389/27,n=e*e*e;return n>t?n:(116*e-16)/r}/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var v=class e{static make(t=ne(),r=200/Math.PI*W(50)/100,n=50,o=2,a=!1){let s=t,c=s[0]*.401288+s[1]*.650173+s[2]*-.051461,h=s[0]*-.250268+s[1]*1.204414+s[2]*.045854,m=s[0]*-.002079+s[1]*.048952+s[2]*.953127,l=.8+o/10,f=l>=.9?nt(.59,.69,(l-.9)*10):nt(.525,.59,(l-.8)*10),C=a?1:l*(1-1/3.6*Math.exp((-r-42)/92));C=C>1?1:C<0?0:C;let u=l,g=[C*(100/c)+1-C,C*(100/h)+1-C,C*(100/m)+1-C],d=1/(5*r+1),b=d*d*d*d,I=1-b,p=b*r+.1*I*I*Math.cbrt(5*r),y=W(n)/t[1],D=1.48+Math.sqrt(y),M=.725/Math.pow(y,.2),S=M,P=[Math.pow(p*g[0]*c/100,.42),Math.pow(p*g[1]*h/100,.42),Math.pow(p*g[2]*m/100,.42)],A=[400*P[0]/(P[0]+27.13),400*P[1]/(P[1]+27.13),400*P[2]/(P[2]+27.13)],B=(2*A[0]+A[1]+.05*A[2])*M;return new e(y,B,M,S,f,u,g,p,Math.pow(p,.25),D)}constructor(t,r,n,o,a,s,c,h,m,l){this.n=t,this.aw=r,this.nbb=n,this.ncb=o,this.c=a,this.nc=s,this.rgbD=c,this.fl=h,this.fLRoot=m,this.z=l}};v.DEFAULT=v.make();/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var z=class e{constructor(t,r,n,o,a,s,c,h,m){this.hue=t,this.chroma=r,this.j=n,this.q=o,this.m=a,this.s=s,this.jstar=c,this.astar=h,this.bstar=m}distance(t){let r=this.jstar-t.jstar,n=this.astar-t.astar,o=this.bstar-t.bstar,a=Math.sqrt(r*r+n*n+o*o);return 1.41*Math.pow(a,.63)}static fromInt(t){return e.fromIntInViewingConditions(t,v.DEFAULT)}static fromIntInViewingConditions(t,r){let n=(t&16711680)>>16,o=(t&65280)>>8,a=t&255,s=Q(n),c=Q(o),h=Q(a),m=.41233895*s+.35762064*c+.18051042*h,l=.2126*s+.7152*c+.0722*h,f=.01932141*s+.11916382*c+.95034478*h,C=.401288*m+.650173*l-.051461*f,u=-.250268*m+1.204414*l+.045854*f,g=-.002079*m+.048952*l+.953127*f,d=r.rgbD[0]*C,b=r.rgbD[1]*u,I=r.rgbD[2]*g,p=Math.pow(r.fl*Math.abs(d)/100,.42),y=Math.pow(r.fl*Math.abs(b)/100,.42),D=Math.pow(r.fl*Math.abs(I)/100,.42),M=E(d)*400*p/(p+27.13),S=E(b)*400*y/(y+27.13),P=E(I)*400*D/(D+27.13),A=(11*M+-12*S+P)/11,B=(M+S-2*P)/9,w=(20*M+20*S+21*P)/20,L=(40*M+20*S+P)/20,q=Math.atan2(B,A)*180/Math.PI,H=q<0?q+360:q>=360?q-360:q,rt=H*Math.PI/180,Ct=L*r.nbb,et=100*Math.pow(Ct/r.aw,r.c*r.z),bt=4/r.c*Math.sqrt(et/100)*(r.aw+4)*r.fLRoot,Ht=H<20.14?H+360:H,Ot=.25*(Math.cos(Ht*Math.PI/180+2)+3.8),Lt=5e4/13*Ot*r.nc*r.ncb*Math.sqrt(A*A+B*B)/(w+.305),At=Math.pow(Lt,.9)*Math.pow(1.64-Math.pow(.29,r.n),.73),$t=At*Math.sqrt(et/100),Jt=$t*r.fLRoot,se=50*Math.sqrt(At*r.c/(r.aw+4)),ie=(1+100*.007)*et/(1+.007*et),Xt=1/.0228*Math.log(1+.0228*Jt),ce=Xt*Math.cos(rt),le=Xt*Math.sin(rt);return new e(H,$t,et,bt,Jt,se,ie,ce,le)}static fromJch(t,r,n){return e.fromJchInViewingConditions(t,r,n,v.DEFAULT)}static fromJchInViewingConditions(t,r,n,o){let a=4/o.c*Math.sqrt(t/100)*(o.aw+4)*o.fLRoot,s=r*o.fLRoot,c=r/Math.sqrt(t/100),h=50*Math.sqrt(c*o.c/(o.aw+4)),m=n*Math.PI/180,l=(1+100*.007)*t/(1+.007*t),f=1/.0228*Math.log(1+.0228*s),C=f*Math.cos(m),u=f*Math.sin(m);return new e(n,r,t,a,s,h,l,C,u)}static fromUcs(t,r,n){return e.fromUcsInViewingConditions(t,r,n,v.DEFAULT)}static fromUcsInViewingConditions(t,r,n,o){let a=r,s=n,c=Math.sqrt(a*a+s*s),m=(Math.exp(c*.0228)-1)/.0228/o.fLRoot,l=Math.atan2(s,a)*(180/Math.PI);l<0&&(l+=360);let f=t/(1-(t-100)*.007);return e.fromJchInViewingConditions(f,m,l,o)}toInt(){return this.viewed(v.DEFAULT)}viewed(t){let r=this.chroma===0||this.j===0?0:this.chroma/Math.sqrt(this.j/100),n=Math.pow(r/Math.pow(1.64-Math.pow(.29,t.n),.73),1/.9),o=this.hue*Math.PI/180,a=.25*(Math.cos(o+2)+3.8),s=t.aw*Math.pow(this.j/100,1/t.c/t.z),c=a*(5e4/13)*t.nc*t.ncb,h=s/t.nbb,m=Math.sin(o),l=Math.cos(o),f=23*(h+.305)*n/(23*c+11*n*l+108*n*m),C=f*l,u=f*m,g=(460*h+451*C+288*u)/1403,d=(460*h-891*C-261*u)/1403,b=(460*h-220*C-6300*u)/1403,I=Math.max(0,27.13*Math.abs(g)/(400-Math.abs(g))),p=E(g)*(100/t.fl)*Math.pow(I,1/.42),y=Math.max(0,27.13*Math.abs(d)/(400-Math.abs(d))),D=E(d)*(100/t.fl)*Math.pow(y,1/.42),M=Math.max(0,27.13*Math.abs(b)/(400-Math.abs(b))),S=E(b)*(100/t.fl)*Math.pow(M,1/.42),P=p/t.rgbD[0],A=D/t.rgbD[1],B=S/t.rgbD[2],w=1.86206786*P-1.01125463*A+.14918677*B,L=.38752654*P+.62144744*A-.00897398*B,Y=-.0158415*P-.03412294*A+1.04996444*B;return Nt(w,L,Y)}static fromXyzInViewingConditions(t,r,n,o){let a=.401288*t+.650173*r-.051461*n,s=-.250268*t+1.204414*r+.045854*n,c=-.002079*t+.048952*r+.953127*n,h=o.rgbD[0]*a,m=o.rgbD[1]*s,l=o.rgbD[2]*c,f=Math.pow(o.fl*Math.abs(h)/100,.42),C=Math.pow(o.fl*Math.abs(m)/100,.42),u=Math.pow(o.fl*Math.abs(l)/100,.42),g=E(h)*400*f/(f+27.13),d=E(m)*400*C/(C+27.13),b=E(l)*400*u/(u+27.13),I=(11*g+-12*d+b)/11,p=(g+d-2*b)/9,y=(20*g+20*d+21*b)/20,D=(40*g+20*d+b)/20,S=Math.atan2(p,I)*180/Math.PI,P=S<0?S+360:S>=360?S-360:S,A=P*Math.PI/180,B=D*o.nbb,w=100*Math.pow(B/o.aw,o.c*o.z),L=4/o.c*Math.sqrt(w/100)*(o.aw+4)*o.fLRoot,Y=P<20.14?P+360:P,q=1/4*(Math.cos(Y*Math.PI/180+2)+3.8),rt=5e4/13*q*o.nc*o.ncb*Math.sqrt(I*I+p*p)/(y+.305),Ct=Math.pow(rt,.9)*Math.pow(1.64-Math.pow(.29,o.n),.73),et=Ct*Math.sqrt(w/100),bt=et*o.fLRoot,Ht=50*Math.sqrt(Ct*o.c/(o.aw+4)),Ot=(1+100*.007)*w/(1+.007*w),Et=Math.log(1+.0228*bt)/.0228,Lt=Et*Math.cos(A),At=Et*Math.sin(A);return new e(P,et,w,L,bt,Ht,Ot,Lt,At)}xyzInViewingConditions(t){let r=this.chroma===0||this.j===0?0:this.chroma/Math.sqrt(this.j/100),n=Math.pow(r/Math.pow(1.64-Math.pow(.29,t.n),.73),1/.9),o=this.hue*Math.PI/180,a=.25*(Math.cos(o+2)+3.8),s=t.aw*Math.pow(this.j/100,1/t.c/t.z),c=a*(5e4/13)*t.nc*t.ncb,h=s/t.nbb,m=Math.sin(o),l=Math.cos(o),f=23*(h+.305)*n/(23*c+11*n*l+108*n*m),C=f*l,u=f*m,g=(460*h+451*C+288*u)/1403,d=(460*h-891*C-261*u)/1403,b=(460*h-220*C-6300*u)/1403,I=Math.max(0,27.13*Math.abs(g)/(400-Math.abs(g))),p=E(g)*(100/t.fl)*Math.pow(I,1/.42),y=Math.max(0,27.13*Math.abs(d)/(400-Math.abs(d))),D=E(d)*(100/t.fl)*Math.pow(y,1/.42),M=Math.max(0,27.13*Math.abs(b)/(400-Math.abs(b))),S=E(b)*(100/t.fl)*Math.pow(M,1/.42),P=p/t.rgbD[0],A=D/t.rgbD[1],B=S/t.rgbD[2],w=1.86206786*P-1.01125463*A+.14918677*B,L=.38752654*P+.62144744*A-.00897398*B,Y=-.0158415*P-.03412294*A+1.04996444*B;return[w,L,Y]}};/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var J=class e{static sanitizeRadians(t){return(t+Math.PI*8)%(Math.PI*2)}static trueDelinearized(t){let r=t/100,n=0;return r<=.0031308?n=r*12.92:n=1.055*Math.pow(r,1/2.4)-.055,n*255}static chromaticAdaptation(t){let r=Math.pow(Math.abs(t),.42);return E(t)*400*r/(r+27.13)}static hueOf(t){let r=ut(t,e.SCALED_DISCOUNT_FROM_LINRGB),n=e.chromaticAdaptation(r[0]),o=e.chromaticAdaptation(r[1]),a=e.chromaticAdaptation(r[2]),s=(11*n+-12*o+a)/11,c=(n+o-2*a)/9;return Math.atan2(c,s)}static areInCyclicOrder(t,r,n){let o=e.sanitizeRadians(r-t),a=e.sanitizeRadians(n-t);return o<a}static intercept(t,r,n){return(r-t)/(n-t)}static lerpPoint(t,r,n){return[t[0]+(n[0]-t[0])*r,t[1]+(n[1]-t[1])*r,t[2]+(n[2]-t[2])*r]}static setCoordinate(t,r,n,o){let a=e.intercept(t[o],r,n[o]);return e.lerpPoint(t,a,n)}static isBounded(t){return 0<=t&&t<=100}static nthVertex(t,r){let n=e.Y_FROM_LINRGB[0],o=e.Y_FROM_LINRGB[1],a=e.Y_FROM_LINRGB[2],s=r%4<=1?0:100,c=r%2===0?0:100;if(r<4){let h=s,m=c,l=(t-h*o-m*a)/n;return e.isBounded(l)?[l,h,m]:[-1,-1,-1]}else if(r<8){let h=s,m=c,l=(t-m*n-h*a)/o;return e.isBounded(l)?[m,l,h]:[-1,-1,-1]}else{let h=s,m=c,l=(t-h*n-m*o)/a;return e.isBounded(l)?[h,m,l]:[-1,-1,-1]}}static bisectToSegment(t,r){let n=[-1,-1,-1],o=n,a=0,s=0,c=!1,h=!0;for(let m=0;m<12;m++){let l=e.nthVertex(t,m);if(l[0]<0)continue;let f=e.hueOf(l);if(!c){n=l,o=l,a=f,s=f,c=!0;continue}(h||e.areInCyclicOrder(a,f,s))&&(h=!1,e.areInCyclicOrder(a,r,f)?(o=l,s=f):(n=l,a=f))}return[n,o]}static midpoint(t,r){return[(t[0]+r[0])/2,(t[1]+r[1])/2,(t[2]+r[2])/2]}static criticalPlaneBelow(t){return Math.floor(t-.5)}static criticalPlaneAbove(t){return Math.ceil(t-.5)}static bisectToLimit(t,r){let n=e.bisectToSegment(t,r),o=n[0],a=e.hueOf(o),s=n[1];for(let c=0;c<3;c++)if(o[c]!==s[c]){let h=-1,m=255;o[c]<s[c]?(h=e.criticalPlaneBelow(e.trueDelinearized(o[c])),m=e.criticalPlaneAbove(e.trueDelinearized(s[c]))):(h=e.criticalPlaneAbove(e.trueDelinearized(o[c])),m=e.criticalPlaneBelow(e.trueDelinearized(s[c])));for(let l=0;l<8&&!(Math.abs(m-h)<=1);l++){let f=Math.floor((h+m)/2),C=e.CRITICAL_PLANES[f],u=e.setCoordinate(o,C,s,c),g=e.hueOf(u);e.areInCyclicOrder(a,r,g)?(s=u,m=f):(o=u,a=g,h=f)}}return e.midpoint(o,s)}static inverseChromaticAdaptation(t){let r=Math.abs(t),n=Math.max(0,27.13*r/(400-r));return E(t)*Math.pow(n,1/.42)}static findResultByJ(t,r,n){let o=Math.sqrt(n)*11,a=v.DEFAULT,s=1/Math.pow(1.64-Math.pow(.29,a.n),.73),h=.25*(Math.cos(t+2)+3.8)*(5e4/13)*a.nc*a.ncb,m=Math.sin(t),l=Math.cos(t);for(let f=0;f<5;f++){let C=o/100,u=r===0||o===0?0:r/Math.sqrt(C),g=Math.pow(u*s,1/.9),b=a.aw*Math.pow(C,1/a.c/a.z)/a.nbb,I=23*(b+.305)*g/(23*h+11*g*l+108*g*m),p=I*l,y=I*m,D=(460*b+451*p+288*y)/1403,M=(460*b-891*p-261*y)/1403,S=(460*b-220*p-6300*y)/1403,P=e.inverseChromaticAdaptation(D),A=e.inverseChromaticAdaptation(M),B=e.inverseChromaticAdaptation(S),w=ut([P,A,B],e.LINRGB_FROM_SCALED_DISCOUNT);if(w[0]<0||w[1]<0||w[2]<0)return 0;let L=e.Y_FROM_LINRGB[0],Y=e.Y_FROM_LINRGB[1],q=e.Y_FROM_LINRGB[2],H=L*w[0]+Y*w[1]+q*w[2];if(H<=0)return 0;if(f===4||Math.abs(H-n)<.002)return w[0]>100.01||w[1]>100.01||w[2]>100.01?0:Vt(w);o=o-(H-n)*o/(2*H)}return 0}static solveToInt(t,r,n){if(r<1e-4||n<1e-4||n>99.9999)return re(n);t=_(t);let o=t/180*Math.PI,a=W(n),s=e.findResultByJ(o,r,a);if(s!==0)return s;let c=e.bisectToLimit(a,o);return Vt(c)}static solveToCam(t,r,n){return z.fromInt(e.solveToInt(t,r,n))}};J.SCALED_DISCOUNT_FROM_LINRGB=[[.001200833568784504,.002389694492170889,.0002795742885861124],[.0005891086651375999,.0029785502573438758,.0003270666104008398],[.00010146692491640572,.0005364214359186694,.0032979401770712076]];J.LINRGB_FROM_SCALED_DISCOUNT=[[1373.2198709594231,-1100.4251190754821,-7.278681089101213],[-271.815969077903,559.6580465940733,-32.46047482791194],[1.9622899599665666,-57.173814538844006,308.7233197812385]];J.Y_FROM_LINRGB=[.2126,.7152,.0722];J.CRITICAL_PLANES=[.015176349177441876,.045529047532325624,.07588174588720938,.10623444424209313,.13658714259697685,.16693984095186062,.19729253930674434,.2276452376616281,.2579979360165119,.28835063437139563,.3188300904430532,.350925934958123,.3848314933096426,.42057480301049466,.458183274052838,.4976837250274023,.5391024159806381,.5824650784040898,.6277969426914107,.6751227633498623,.7244668422128921,.775853049866786,.829304845476233,.8848452951698498,.942497089126609,1.0022825574869039,1.0642236851973577,1.1283421258858297,1.1946592148522128,1.2631959812511864,1.3339731595349034,1.407011200216447,1.4823302800086415,1.5599503113873272,1.6398909516233677,1.7221716113234105,1.8068114625156377,1.8938294463134073,1.9832442801866852,2.075074464868551,2.1693382909216234,2.2660538449872063,2.36523901573795,2.4669114995532007,2.5710888059345764,2.6777882626779785,2.7870270208169257,2.898822059350997,3.0131901897720907,3.1301480604002863,3.2497121605402226,3.3718988244681087,3.4967242352587946,3.624204428461639,3.754355295633311,3.887192587735158,4.022731918402185,4.160988767090289,4.301978482107941,4.445716283538092,4.592217266055746,4.741496401646282,4.893568542229298,5.048448422192488,5.20615066083972,5.3666897647573375,5.5300801301023865,5.696336044816294,5.865471690767354,6.037501145825082,6.212438385869475,6.390297286737924,6.571091626112461,6.7548350853498045,6.941541251256611,7.131223617812143,7.323895587840543,7.5195704746346665,7.7182615035334345,7.919981813454504,8.124744458384042,8.332562408825165,8.543448553206703,8.757415699253682,8.974476575321063,9.194643831691977,9.417930041841839,9.644347703669503,9.873909240696694,10.106627003236781,10.342513269534024,10.58158024687427,10.8238400726681,11.069304815507364,11.317986476196008,11.569896988756009,11.825048221409341,12.083451977536606,12.345119996613247,12.610063955123938,12.878295467455942,13.149826086772048,13.42466730586372,13.702830557985108,13.984327217668513,14.269168601521828,14.55736596900856,14.848930523210871,15.143873411576273,15.44220572664832,15.743938506781891,16.04908273684337,16.35764934889634,16.66964922287304,16.985093187232053,17.30399201960269,17.62635644741625,17.95219714852476,18.281524751807332,18.614349837764564,18.95068293910138,19.290534541298456,19.633915083172692,19.98083495742689,20.331304511189067,20.685334046541502,21.042933821039977,21.404114048223256,21.76888489811322,22.137256497705877,22.50923893145328,22.884842241736916,23.264076429332462,23.6469514538663,24.033477234264016,24.42366364919083,24.817520537484558,25.21505769858089,25.61628489293138,26.021211842414342,26.429848230738664,26.842203703840827,27.258287870275353,27.678110301598522,28.10168053274597,28.529008062403893,28.96010235337422,29.39497283293396,29.83362889318845,30.276079891419332,30.722335150426627,31.172403958865512,31.62629557157785,32.08401920991837,32.54558406207592,33.010999283389665,33.4802739966603,33.953417292456834,34.430438229418264,34.911345834551085,35.39614910352207,35.88485700094671,36.37747846067349,36.87402238606382,37.37449765026789,37.87891309649659,38.38727753828926,38.89959975977785,39.41588851594697,39.93615253289054,40.460400508064545,40.98864111053629,41.520882981230194,42.05713473317016,42.597404951718396,43.141702194811224,43.6900349931913,44.24241185063697,44.798841244188324,45.35933162437017,45.92389141541209,46.49252901546552,47.065252796817916,47.64207110610409,48.22299226451468,48.808024568002054,49.3971762874833,49.9904556690408,50.587870934119984,51.189430279724725,51.79514187861014,52.40501387947288,53.0190544071392,53.637271562750364,54.259673423945976,54.88626804504493,55.517063457223934,56.15206766869424,56.79128866487574,57.43473440856916,58.08241284012621,58.734331877617365,59.39049941699807,60.05092333227251,60.715611475655585,61.38457167773311,62.057811747619894,62.7353394731159,63.417162620860914,64.10328893648692,64.79372614476921,65.48848194977529,66.18756403501224,66.89098006357258,67.59873767827808,68.31084450182222,69.02730813691093,69.74813616640164,70.47333615344107,71.20291564160104,71.93688215501312,72.67524319850172,73.41800625771542,74.16517879925733,74.9167682708136,75.67278210128072,76.43322770089146,77.1981124613393,77.96744375590167,78.74122893956174,79.51947534912904,80.30219030335869,81.08938110306934,81.88105503125999,82.67721935322541,83.4778813166706,84.28304815182372,85.09272707154808,85.90692527145302,86.72564993000343,87.54890820862819,88.3767072518277,89.2090541872801,90.04595612594655,90.88742016217518,91.73345337380438,92.58406282226491,93.43925555268066,94.29903859396902,95.16341895893969,96.03240364439274,96.9059996312159,97.78421388448044,98.6670533535366,99.55452497210776];/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var F=class e{static from(t,r,n){return new e(J.solveToInt(t,r,n))}static fromInt(t){return new e(t)}toInt(){return this.argb}get hue(){return this.internalHue}set hue(t){this.setInternalState(J.solveToInt(t,this.internalChroma,this.internalTone))}get chroma(){return this.internalChroma}set chroma(t){this.setInternalState(J.solveToInt(this.internalHue,t,this.internalTone))}get tone(){return this.internalTone}set tone(t){this.setInternalState(J.solveToInt(this.internalHue,this.internalChroma,t))}constructor(t){this.argb=t;let r=z.fromInt(t);this.internalHue=r.hue,this.internalChroma=r.chroma,this.internalTone=ft(t),this.argb=t}setInternalState(t){let r=z.fromInt(t);this.internalHue=r.hue,this.internalChroma=r.chroma,this.internalTone=ft(t),this.argb=t}inViewingConditions(t){let n=z.fromInt(this.toInt()).xyzInViewingConditions(t),o=z.fromXyzInViewingConditions(n[0],n[1],n[2],v.make());return e.from(o.hue,o.chroma,pt(n[1]))}};/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var Tt=class e{static harmonize(t,r){let n=F.fromInt(t),o=F.fromInt(r),a=kt(n.hue,o.hue),s=Math.min(a*.5,15),c=_(n.hue+s*Zt(n.hue,o.hue));return F.from(c,n.chroma,n.tone).toInt()}static hctHue(t,r,n){let o=e.cam16Ucs(t,r,n),a=z.fromInt(o),s=z.fromInt(t);return F.from(a.hue,s.chroma,ft(t)).toInt()}static cam16Ucs(t,r,n){let o=z.fromInt(t),a=z.fromInt(r),s=o.jstar,c=o.astar,h=o.bstar,m=a.jstar,l=a.astar,f=a.bstar,C=s+(m-s)*n,u=c+(l-c)*n,g=h+(f-h)*n;return z.fromUcs(C,u,g).toInt()}};/**
 * @license
 * Copyright 2022 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var V=class e{static ratioOfTones(t,r){return t=at(0,100,t),r=at(0,100,r),e.ratioOfYs(W(t),W(r))}static ratioOfYs(t,r){let n=t>r?t:r,o=n===r?t:r;return(n+5)/(o+5)}static lighter(t,r){if(t<0||t>100)return-1;let n=W(t),o=r*(n+5)-5,a=e.ratioOfYs(o,n),s=Math.abs(a-r);if(a<r&&s>.04)return-1;let c=pt(o)+.4;return c<0||c>100?-1:c}static darker(t,r){if(t<0||t>100)return-1;let n=W(t),o=(n+5)/r-5,a=e.ratioOfYs(n,o),s=Math.abs(a-r);if(a<r&&s>.04)return-1;let c=pt(o)-.4;return c<0||c>100?-1:c}static lighterUnsafe(t,r){let n=e.lighter(t,r);return n<0?100:n}static darkerUnsafe(t,r){let n=e.darker(t,r);return n<0?0:n}};/**
 * @license
 * Copyright 2023 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var lt=class e{static isDisliked(t){let r=Math.round(t.hue)>=90&&Math.round(t.hue)<=111,n=Math.round(t.chroma)>16,o=Math.round(t.tone)<65;return r&&n&&o}static fixIfDisliked(t){return e.isDisliked(t)?F.from(t.hue,t.chroma,70):t}};/**
 * @license
 * Copyright 2022 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var x=class e{static fromPalette(t){var r,n;return new e((r=t.name)!=null?r:"",t.palette,t.tone,(n=t.isBackground)!=null?n:!1,t.background,t.secondBackground,t.contrastCurve,t.toneDeltaPair)}constructor(t,r,n,o,a,s,c,h){if(this.name=t,this.palette=r,this.tone=n,this.isBackground=o,this.background=a,this.secondBackground=s,this.contrastCurve=c,this.toneDeltaPair=h,this.hctCache=new Map,!a&&s)throw new Error(`Color ${t} has secondBackgrounddefined, but background is not defined.`);if(!a&&c)throw new Error(`Color ${t} has contrastCurvedefined, but background is not defined.`);if(a&&!c)throw new Error(`Color ${t} has backgrounddefined, but contrastCurve is not defined.`)}getArgb(t){return this.getHct(t).toInt()}getHct(t){let r=this.hctCache.get(t);if(r!=null)return r;let n=this.getTone(t),o=this.palette(t).getHct(n);return this.hctCache.size>4&&this.hctCache.clear(),this.hctCache.set(t,o),o}getTone(t){let r=t.contrastLevel<0;if(this.toneDeltaPair){let n=this.toneDeltaPair(t),o=n.roleA,a=n.roleB,s=n.delta,c=n.polarity,h=n.stayTogether,l=this.background(t).getTone(t),f=c==="nearer"||c==="lighter"&&!t.isDark||c==="darker"&&t.isDark,C=f?o:a,u=f?a:o,g=this.name===C.name,d=t.isDark?1:-1,b=C.contrastCurve.getContrast(t.contrastLevel),I=u.contrastCurve.getContrast(t.contrastLevel),p=C.tone(t),y=V.ratioOfTones(l,p)>=b?p:e.foregroundTone(l,b),D=u.tone(t),M=V.ratioOfTones(l,D)>=I?D:e.foregroundTone(l,I);return r&&(y=e.foregroundTone(l,b),M=e.foregroundTone(l,I)),(M-y)*d>=s||(M=at(0,100,y+s*d),(M-y)*d>=s||(y=at(0,100,M-s*d))),50<=y&&y<60?d>0?(y=60,M=Math.max(M,y+s*d)):(y=49,M=Math.min(M,y+s*d)):50<=M&&M<60&&(h?d>0?(y=60,M=Math.max(M,y+s*d)):(y=49,M=Math.min(M,y+s*d)):d>0?M=60:M=49),g?y:M}else{let n=this.tone(t);if(this.background==null)return n;let o=this.background(t).getTone(t),a=this.contrastCurve.getContrast(t.contrastLevel);if(V.ratioOfTones(o,n)>=a||(n=e.foregroundTone(o,a)),r&&(n=e.foregroundTone(o,a)),this.isBackground&&50<=n&&n<60&&(V.ratioOfTones(49,o)>=a?n=49:n=60),this.secondBackground){let[s,c]=[this.background,this.secondBackground],[h,m]=[s(t).getTone(t),c(t).getTone(t)],[l,f]=[Math.max(h,m),Math.min(h,m)];if(V.ratioOfTones(l,n)>=a&&V.ratioOfTones(f,n)>=a)return n;let C=V.lighter(l,a),u=V.darker(f,a),g=[];return C!==-1&&g.push(C),u!==-1&&g.push(u),e.tonePrefersLightForeground(h)||e.tonePrefersLightForeground(m)?C<0?100:C:g.length===1?g[0]:u<0?0:u}return n}}static foregroundTone(t,r){let n=V.lighterUnsafe(t,r),o=V.darkerUnsafe(t,r),a=V.ratioOfTones(n,t),s=V.ratioOfTones(o,t);if(e.tonePrefersLightForeground(t)){let h=Math.abs(a-s)<.1&&a<r&&s<r;return a>=r||a>=s||h?n:o}else return s>=r||s>=a?o:n}static tonePrefersLightForeground(t){return Math.round(t)<60}static toneAllowsLightForeground(t){return Math.round(t)<=49}static enableLightForeground(t){return e.tonePrefersLightForeground(t)&&!e.toneAllowsLightForeground(t)?49:t}};/**
 * @license
 * Copyright 2022 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var N;(function(e){e[e.MONOCHROME=0]="MONOCHROME",e[e.NEUTRAL=1]="NEUTRAL",e[e.TONAL_SPOT=2]="TONAL_SPOT",e[e.VIBRANT=3]="VIBRANT",e[e.EXPRESSIVE=4]="EXPRESSIVE",e[e.FIDELITY=5]="FIDELITY",e[e.CONTENT=6]="CONTENT",e[e.RAINBOW=7]="RAINBOW",e[e.FRUIT_SALAD=8]="FRUIT_SALAD"})(N||(N={}));/**
 * @license
 * Copyright 2023 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var k=class{constructor(t,r,n,o){this.low=t,this.normal=r,this.medium=n,this.high=o}getContrast(t){return t<=-1?this.low:t<0?nt(this.low,this.normal,(t- -1)/1):t<.5?nt(this.normal,this.medium,(t-0)/.5):t<1?nt(this.medium,this.high,(t-.5)/.5):this.high}};/**
 * @license
 * Copyright 2023 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var O=class{constructor(t,r,n,o,a){this.roleA=t,this.roleB=r,this.delta=n,this.polarity=o,this.stayTogether=a}};/**
 * @license
 * Copyright 2022 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */function ht(e){return e.variant===N.FIDELITY||e.variant===N.CONTENT}function R(e){return e.variant===N.MONOCHROME}function Pe(e,t,r,n){let o=r,a=F.from(e,t,r);if(a.chroma<t){let s=a.chroma;for(;a.chroma<t;){o+=n?-1:1;let c=F.from(e,t,o);if(s>c.chroma||Math.abs(c.chroma-t)<.4)break;let h=Math.abs(c.chroma-t),m=Math.abs(a.chroma-t);h<m&&(a=c),s=Math.max(s,c.chroma)}}return o}function xe(e){return v.make(void 0,void 0,e.isDark?30:80,void 0,void 0)}function Gt(e,t){let r=e.inViewingConditions(xe(t));return x.tonePrefersLightForeground(e.tone)&&!x.toneAllowsLightForeground(r.tone)?x.enableLightForeground(e.tone):x.enableLightForeground(r.tone)}var i=class e{static highestSurface(t){return t.isDark?e.surfaceBright:e.surfaceDim}};i.contentAccentToneDelta=15;i.primaryPaletteKeyColor=x.fromPalette({name:"primary_palette_key_color",palette:e=>e.primaryPalette,tone:e=>e.primaryPalette.keyColor.tone});i.secondaryPaletteKeyColor=x.fromPalette({name:"secondary_palette_key_color",palette:e=>e.secondaryPalette,tone:e=>e.secondaryPalette.keyColor.tone});i.tertiaryPaletteKeyColor=x.fromPalette({name:"tertiary_palette_key_color",palette:e=>e.tertiaryPalette,tone:e=>e.tertiaryPalette.keyColor.tone});i.neutralPaletteKeyColor=x.fromPalette({name:"neutral_palette_key_color",palette:e=>e.neutralPalette,tone:e=>e.neutralPalette.keyColor.tone});i.neutralVariantPaletteKeyColor=x.fromPalette({name:"neutral_variant_palette_key_color",palette:e=>e.neutralVariantPalette,tone:e=>e.neutralVariantPalette.keyColor.tone});i.background=x.fromPalette({name:"background",palette:e=>e.neutralPalette,tone:e=>e.isDark?6:98,isBackground:!0});i.onBackground=x.fromPalette({name:"on_background",palette:e=>e.neutralPalette,tone:e=>e.isDark?90:10,background:e=>i.background,contrastCurve:new k(3,3,4.5,7)});i.surface=x.fromPalette({name:"surface",palette:e=>e.neutralPalette,tone:e=>e.isDark?6:98,isBackground:!0});i.surfaceDim=x.fromPalette({name:"surface_dim",palette:e=>e.neutralPalette,tone:e=>e.isDark?6:87,isBackground:!0});i.surfaceBright=x.fromPalette({name:"surface_bright",palette:e=>e.neutralPalette,tone:e=>e.isDark?24:98,isBackground:!0});i.surfaceContainerLowest=x.fromPalette({name:"surface_container_lowest",palette:e=>e.neutralPalette,tone:e=>e.isDark?4:100,isBackground:!0});i.surfaceContainerLow=x.fromPalette({name:"surface_container_low",palette:e=>e.neutralPalette,tone:e=>e.isDark?10:96,isBackground:!0});i.surfaceContainer=x.fromPalette({name:"surface_container",palette:e=>e.neutralPalette,tone:e=>e.isDark?12:94,isBackground:!0});i.surfaceContainerHigh=x.fromPalette({name:"surface_container_high",palette:e=>e.neutralPalette,tone:e=>e.isDark?17:92,isBackground:!0});i.surfaceContainerHighest=x.fromPalette({name:"surface_container_highest",palette:e=>e.neutralPalette,tone:e=>e.isDark?22:90,isBackground:!0});i.onSurface=x.fromPalette({name:"on_surface",palette:e=>e.neutralPalette,tone:e=>e.isDark?90:10,background:e=>i.highestSurface(e),contrastCurve:new k(4.5,7,11,21)});i.surfaceVariant=x.fromPalette({name:"surface_variant",palette:e=>e.neutralVariantPalette,tone:e=>e.isDark?30:90,isBackground:!0});i.onSurfaceVariant=x.fromPalette({name:"on_surface_variant",palette:e=>e.neutralVariantPalette,tone:e=>e.isDark?80:30,background:e=>i.highestSurface(e),contrastCurve:new k(3,4.5,7,11)});i.inverseSurface=x.fromPalette({name:"inverse_surface",palette:e=>e.neutralPalette,tone:e=>e.isDark?90:20});i.inverseOnSurface=x.fromPalette({name:"inverse_on_surface",palette:e=>e.neutralPalette,tone:e=>e.isDark?20:95,background:e=>i.inverseSurface,contrastCurve:new k(4.5,7,11,21)});i.outline=x.fromPalette({name:"outline",palette:e=>e.neutralVariantPalette,tone:e=>e.isDark?60:50,background:e=>i.highestSurface(e),contrastCurve:new k(1.5,3,4.5,7)});i.outlineVariant=x.fromPalette({name:"outline_variant",palette:e=>e.neutralVariantPalette,tone:e=>e.isDark?30:80,background:e=>i.highestSurface(e),contrastCurve:new k(1,1,3,7)});i.shadow=x.fromPalette({name:"shadow",palette:e=>e.neutralPalette,tone:e=>0});i.scrim=x.fromPalette({name:"scrim",palette:e=>e.neutralPalette,tone:e=>0});i.surfaceTint=x.fromPalette({name:"surface_tint",palette:e=>e.primaryPalette,tone:e=>e.isDark?80:40,isBackground:!0});i.primary=x.fromPalette({name:"primary",palette:e=>e.primaryPalette,tone:e=>R(e)?e.isDark?100:0:e.isDark?80:40,isBackground:!0,background:e=>i.highestSurface(e),contrastCurve:new k(3,4.5,7,11),toneDeltaPair:e=>new O(i.primaryContainer,i.primary,15,"nearer",!1)});i.onPrimary=x.fromPalette({name:"on_primary",palette:e=>e.primaryPalette,tone:e=>R(e)?e.isDark?10:90:e.isDark?20:100,background:e=>i.primary,contrastCurve:new k(4.5,7,11,21)});i.primaryContainer=x.fromPalette({name:"primary_container",palette:e=>e.primaryPalette,tone:e=>ht(e)?Gt(e.sourceColorHct,e):R(e)?e.isDark?85:25:e.isDark?30:90,isBackground:!0,background:e=>i.highestSurface(e),contrastCurve:new k(1,1,3,7),toneDeltaPair:e=>new O(i.primaryContainer,i.primary,15,"nearer",!1)});i.onPrimaryContainer=x.fromPalette({name:"on_primary_container",palette:e=>e.primaryPalette,tone:e=>ht(e)?x.foregroundTone(i.primaryContainer.tone(e),4.5):R(e)?e.isDark?0:100:e.isDark?90:10,background:e=>i.primaryContainer,contrastCurve:new k(4.5,7,11,21)});i.inversePrimary=x.fromPalette({name:"inverse_primary",palette:e=>e.primaryPalette,tone:e=>e.isDark?40:80,background:e=>i.inverseSurface,contrastCurve:new k(3,4.5,7,11)});i.secondary=x.fromPalette({name:"secondary",palette:e=>e.secondaryPalette,tone:e=>e.isDark?80:40,isBackground:!0,background:e=>i.highestSurface(e),contrastCurve:new k(3,4.5,7,11),toneDeltaPair:e=>new O(i.secondaryContainer,i.secondary,15,"nearer",!1)});i.onSecondary=x.fromPalette({name:"on_secondary",palette:e=>e.secondaryPalette,tone:e=>R(e)?e.isDark?10:100:e.isDark?20:100,background:e=>i.secondary,contrastCurve:new k(4.5,7,11,21)});i.secondaryContainer=x.fromPalette({name:"secondary_container",palette:e=>e.secondaryPalette,tone:e=>{let t=e.isDark?30:90;if(R(e))return e.isDark?30:85;if(!ht(e))return t;let r=Pe(e.secondaryPalette.hue,e.secondaryPalette.chroma,t,!e.isDark);return r=Gt(e.secondaryPalette.getHct(r),e),r},isBackground:!0,background:e=>i.highestSurface(e),contrastCurve:new k(1,1,3,7),toneDeltaPair:e=>new O(i.secondaryContainer,i.secondary,15,"nearer",!1)});i.onSecondaryContainer=x.fromPalette({name:"on_secondary_container",palette:e=>e.secondaryPalette,tone:e=>ht(e)?x.foregroundTone(i.secondaryContainer.tone(e),4.5):e.isDark?90:10,background:e=>i.secondaryContainer,contrastCurve:new k(4.5,7,11,21)});i.tertiary=x.fromPalette({name:"tertiary",palette:e=>e.tertiaryPalette,tone:e=>R(e)?e.isDark?90:25:e.isDark?80:40,isBackground:!0,background:e=>i.highestSurface(e),contrastCurve:new k(3,4.5,7,11),toneDeltaPair:e=>new O(i.tertiaryContainer,i.tertiary,15,"nearer",!1)});i.onTertiary=x.fromPalette({name:"on_tertiary",palette:e=>e.tertiaryPalette,tone:e=>R(e)?e.isDark?10:90:e.isDark?20:100,background:e=>i.tertiary,contrastCurve:new k(4.5,7,11,21)});i.tertiaryContainer=x.fromPalette({name:"tertiary_container",palette:e=>e.tertiaryPalette,tone:e=>{if(R(e))return e.isDark?60:49;if(!ht(e))return e.isDark?30:90;let t=Gt(e.tertiaryPalette.getHct(e.sourceColorHct.tone),e),r=e.tertiaryPalette.getHct(t);return lt.fixIfDisliked(r).tone},isBackground:!0,background:e=>i.highestSurface(e),contrastCurve:new k(1,1,3,7),toneDeltaPair:e=>new O(i.tertiaryContainer,i.tertiary,15,"nearer",!1)});i.onTertiaryContainer=x.fromPalette({name:"on_tertiary_container",palette:e=>e.tertiaryPalette,tone:e=>R(e)?e.isDark?0:100:ht(e)?x.foregroundTone(i.tertiaryContainer.tone(e),4.5):e.isDark?90:10,background:e=>i.tertiaryContainer,contrastCurve:new k(4.5,7,11,21)});i.error=x.fromPalette({name:"error",palette:e=>e.errorPalette,tone:e=>e.isDark?80:40,isBackground:!0,background:e=>i.highestSurface(e),contrastCurve:new k(3,4.5,7,11),toneDeltaPair:e=>new O(i.errorContainer,i.error,15,"nearer",!1)});i.onError=x.fromPalette({name:"on_error",palette:e=>e.errorPalette,tone:e=>e.isDark?20:100,background:e=>i.error,contrastCurve:new k(4.5,7,11,21)});i.errorContainer=x.fromPalette({name:"error_container",palette:e=>e.errorPalette,tone:e=>e.isDark?30:90,isBackground:!0,background:e=>i.highestSurface(e),contrastCurve:new k(1,1,3,7),toneDeltaPair:e=>new O(i.errorContainer,i.error,15,"nearer",!1)});i.onErrorContainer=x.fromPalette({name:"on_error_container",palette:e=>e.errorPalette,tone:e=>e.isDark?90:10,background:e=>i.errorContainer,contrastCurve:new k(4.5,7,11,21)});i.primaryFixed=x.fromPalette({name:"primary_fixed",palette:e=>e.primaryPalette,tone:e=>R(e)?40:90,isBackground:!0,background:e=>i.highestSurface(e),contrastCurve:new k(1,1,3,7),toneDeltaPair:e=>new O(i.primaryFixed,i.primaryFixedDim,10,"lighter",!0)});i.primaryFixedDim=x.fromPalette({name:"primary_fixed_dim",palette:e=>e.primaryPalette,tone:e=>R(e)?30:80,isBackground:!0,background:e=>i.highestSurface(e),contrastCurve:new k(1,1,3,7),toneDeltaPair:e=>new O(i.primaryFixed,i.primaryFixedDim,10,"lighter",!0)});i.onPrimaryFixed=x.fromPalette({name:"on_primary_fixed",palette:e=>e.primaryPalette,tone:e=>R(e)?100:10,background:e=>i.primaryFixedDim,secondBackground:e=>i.primaryFixed,contrastCurve:new k(4.5,7,11,21)});i.onPrimaryFixedVariant=x.fromPalette({name:"on_primary_fixed_variant",palette:e=>e.primaryPalette,tone:e=>R(e)?90:30,background:e=>i.primaryFixedDim,secondBackground:e=>i.primaryFixed,contrastCurve:new k(3,4.5,7,11)});i.secondaryFixed=x.fromPalette({name:"secondary_fixed",palette:e=>e.secondaryPalette,tone:e=>R(e)?80:90,isBackground:!0,background:e=>i.highestSurface(e),contrastCurve:new k(1,1,3,7),toneDeltaPair:e=>new O(i.secondaryFixed,i.secondaryFixedDim,10,"lighter",!0)});i.secondaryFixedDim=x.fromPalette({name:"secondary_fixed_dim",palette:e=>e.secondaryPalette,tone:e=>R(e)?70:80,isBackground:!0,background:e=>i.highestSurface(e),contrastCurve:new k(1,1,3,7),toneDeltaPair:e=>new O(i.secondaryFixed,i.secondaryFixedDim,10,"lighter",!0)});i.onSecondaryFixed=x.fromPalette({name:"on_secondary_fixed",palette:e=>e.secondaryPalette,tone:e=>10,background:e=>i.secondaryFixedDim,secondBackground:e=>i.secondaryFixed,contrastCurve:new k(4.5,7,11,21)});i.onSecondaryFixedVariant=x.fromPalette({name:"on_secondary_fixed_variant",palette:e=>e.secondaryPalette,tone:e=>R(e)?25:30,background:e=>i.secondaryFixedDim,secondBackground:e=>i.secondaryFixed,contrastCurve:new k(3,4.5,7,11)});i.tertiaryFixed=x.fromPalette({name:"tertiary_fixed",palette:e=>e.tertiaryPalette,tone:e=>R(e)?40:90,isBackground:!0,background:e=>i.highestSurface(e),contrastCurve:new k(1,1,3,7),toneDeltaPair:e=>new O(i.tertiaryFixed,i.tertiaryFixedDim,10,"lighter",!0)});i.tertiaryFixedDim=x.fromPalette({name:"tertiary_fixed_dim",palette:e=>e.tertiaryPalette,tone:e=>R(e)?30:80,isBackground:!0,background:e=>i.highestSurface(e),contrastCurve:new k(1,1,3,7),toneDeltaPair:e=>new O(i.tertiaryFixed,i.tertiaryFixedDim,10,"lighter",!0)});i.onTertiaryFixed=x.fromPalette({name:"on_tertiary_fixed",palette:e=>e.tertiaryPalette,tone:e=>R(e)?100:10,background:e=>i.tertiaryFixedDim,secondBackground:e=>i.tertiaryFixed,contrastCurve:new k(4.5,7,11,21)});i.onTertiaryFixedVariant=x.fromPalette({name:"on_tertiary_fixed_variant",palette:e=>e.tertiaryPalette,tone:e=>R(e)?90:30,background:e=>i.tertiaryFixedDim,secondBackground:e=>i.tertiaryFixed,contrastCurve:new k(3,4.5,7,11)});/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var T=class e{static fromInt(t){let r=F.fromInt(t);return e.fromHct(r)}static fromHct(t){return new e(t.hue,t.chroma,t)}static fromHueAndChroma(t,r){return new e(t,r,e.createKeyColor(t,r))}constructor(t,r,n){this.hue=t,this.chroma=r,this.keyColor=n,this.cache=new Map}static createKeyColor(t,r){let o=F.from(t,r,50),a=Math.abs(o.chroma-r);for(let s=1;s<50;s+=1){if(Math.round(r)===Math.round(o.chroma))return o;let c=F.from(t,r,50+s),h=Math.abs(c.chroma-r);h<a&&(a=h,o=c);let m=F.from(t,r,50-s),l=Math.abs(m.chroma-r);l<a&&(a=l,o=m)}return o}tone(t){let r=this.cache.get(t);return r===void 0&&(r=F.from(this.hue,this.chroma,t).toInt(),this.cache.set(t,r)),r}getHct(t){return F.fromInt(this.tone(t))}};/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var X=class e{static of(t){return new e(t,!1)}static contentOf(t){return new e(t,!0)}static fromColors(t){return e.createPaletteFromColors(!1,t)}static contentFromColors(t){return e.createPaletteFromColors(!0,t)}static createPaletteFromColors(t,r){let n=new e(r.primary,t);if(r.secondary){let o=new e(r.secondary,t);n.a2=o.a1}if(r.tertiary){let o=new e(r.tertiary,t);n.a3=o.a1}if(r.error){let o=new e(r.error,t);n.error=o.a1}if(r.neutral){let o=new e(r.neutral,t);n.n1=o.n1}if(r.neutralVariant){let o=new e(r.neutralVariant,t);n.n2=o.n2}return n}constructor(t,r){let n=F.fromInt(t),o=n.hue,a=n.chroma;r?(this.a1=T.fromHueAndChroma(o,a),this.a2=T.fromHueAndChroma(o,a/3),this.a3=T.fromHueAndChroma(o+60,a/2),this.n1=T.fromHueAndChroma(o,Math.min(a/12,4)),this.n2=T.fromHueAndChroma(o,Math.min(a/6,8))):(this.a1=T.fromHueAndChroma(o,Math.max(48,a)),this.a2=T.fromHueAndChroma(o,16),this.a3=T.fromHueAndChroma(o+60,24),this.n1=T.fromHueAndChroma(o,4),this.n2=T.fromHueAndChroma(o,8)),this.error=T.fromHueAndChroma(25,84)}};/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var wt=class{fromInt(t){return Ut(t)}toInt(t){return ee(t[0],t[1],t[2])}distance(t,r){let n=t[0]-r[0],o=t[1]-r[1],a=t[2]-r[2];return n*n+o*o+a*a}};/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var Ce=10,be=3,Bt=class{static quantize(t,r,n){let o=new Map,a=new Array,s=new Array,c=new wt,h=0;for(let p=0;p<t.length;p++){let y=t[p],D=o.get(y);D===void 0?(h++,a.push(c.fromInt(y)),s.push(y),o.set(y,1)):o.set(y,D+1)}let m=new Array;for(let p=0;p<h;p++){let y=s[p],D=o.get(y);D!==void 0&&(m[p]=D)}let l=Math.min(n,h);r.length>0&&(l=Math.min(l,r.length));let f=new Array;for(let p=0;p<r.length;p++)f.push(c.fromInt(r[p]));let C=l-f.length;if(r.length===0&&C>0)for(let p=0;p<C;p++){let y=Math.random()*100,D=Math.random()*201+-100,M=Math.random()*201+-100;f.push(new Array(y,D,M))}let u=new Array;for(let p=0;p<h;p++)u.push(Math.floor(Math.random()*l));let g=new Array;for(let p=0;p<l;p++){g.push(new Array);for(let y=0;y<l;y++)g[p].push(0)}let d=new Array;for(let p=0;p<l;p++){d.push(new Array);for(let y=0;y<l;y++)d[p].push(new qt)}let b=new Array;for(let p=0;p<l;p++)b.push(0);for(let p=0;p<Ce;p++){for(let P=0;P<l;P++){for(let A=P+1;A<l;A++){let B=c.distance(f[P],f[A]);d[A][P].distance=B,d[A][P].index=P,d[P][A].distance=B,d[P][A].index=A}d[P].sort();for(let A=0;A<l;A++)g[P][A]=d[P][A].index}let y=0;for(let P=0;P<h;P++){let A=a[P],B=u[P],w=f[B],L=c.distance(A,w),Y=L,q=-1;for(let H=0;H<l;H++){if(d[B][H].distance>=4*L)continue;let rt=c.distance(A,f[H]);rt<Y&&(Y=rt,q=H)}q!==-1&&Math.abs(Math.sqrt(Y)-Math.sqrt(L))>be&&(y++,u[P]=q)}if(y===0&&p!==0)break;let D=new Array(l).fill(0),M=new Array(l).fill(0),S=new Array(l).fill(0);for(let P=0;P<l;P++)b[P]=0;for(let P=0;P<h;P++){let A=u[P],B=a[P],w=m[P];b[A]+=w,D[A]+=B[0]*w,M[A]+=B[1]*w,S[A]+=B[2]*w}for(let P=0;P<l;P++){let A=b[P];if(A===0){f[P]=[0,0,0];continue}let B=D[P]/A,w=M[P]/A,L=S[P]/A;f[P]=[B,w,L]}}let I=new Map;for(let p=0;p<l;p++){let y=b[p];if(y===0)continue;let D=c.toInt(f[p]);I.has(D)||I.set(D,y)}return I}},qt=class{constructor(){this.distance=-1,this.index=-1}};/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var Ft=class{static quantize(t){var n;let r=new Map;for(let o=0;o<t.length;o++){let a=t[o];te(a)<255||r.set(a,((n=r.get(a))!=null?n:0)+1)}return r}};/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var St=5,K=33,dt=35937,U={RED:"red",GREEN:"green",BLUE:"blue"},Rt=class{constructor(t=[],r=[],n=[],o=[],a=[],s=[]){this.weights=t,this.momentsR=r,this.momentsG=n,this.momentsB=o,this.moments=a,this.cubes=s}quantize(t,r){this.constructHistogram(t),this.computeMoments();let n=this.createBoxes(r);return this.createResult(n.resultCount)}constructHistogram(t){var n;this.weights=Array.from({length:dt}).fill(0),this.momentsR=Array.from({length:dt}).fill(0),this.momentsG=Array.from({length:dt}).fill(0),this.momentsB=Array.from({length:dt}).fill(0),this.moments=Array.from({length:dt}).fill(0);let r=Ft.quantize(t);for(let[o,a]of r.entries()){let s=st(o),c=it(o),h=ct(o),m=8-St,l=(s>>m)+1,f=(c>>m)+1,C=(h>>m)+1,u=this.getIndex(l,f,C);this.weights[u]=((n=this.weights[u])!=null?n:0)+a,this.momentsR[u]+=a*s,this.momentsG[u]+=a*c,this.momentsB[u]+=a*h,this.moments[u]+=a*(s*s+c*c+h*h)}}computeMoments(){for(let t=1;t<K;t++){let r=Array.from({length:K}).fill(0),n=Array.from({length:K}).fill(0),o=Array.from({length:K}).fill(0),a=Array.from({length:K}).fill(0),s=Array.from({length:K}).fill(0);for(let c=1;c<K;c++){let h=0,m=0,l=0,f=0,C=0;for(let u=1;u<K;u++){let g=this.getIndex(t,c,u);h+=this.weights[g],m+=this.momentsR[g],l+=this.momentsG[g],f+=this.momentsB[g],C+=this.moments[g],r[u]+=h,n[u]+=m,o[u]+=l,a[u]+=f,s[u]+=C;let d=this.getIndex(t-1,c,u);this.weights[g]=this.weights[d]+r[u],this.momentsR[g]=this.momentsR[d]+n[u],this.momentsG[g]=this.momentsG[d]+o[u],this.momentsB[g]=this.momentsB[d]+a[u],this.moments[g]=this.moments[d]+s[u]}}}}createBoxes(t){this.cubes=Array.from({length:t}).fill(0).map(()=>new jt);let r=Array.from({length:t}).fill(0);this.cubes[0].r0=0,this.cubes[0].g0=0,this.cubes[0].b0=0,this.cubes[0].r1=K-1,this.cubes[0].g1=K-1,this.cubes[0].b1=K-1;let n=t,o=0;for(let a=1;a<t;a++){this.cut(this.cubes[o],this.cubes[a])?(r[o]=this.cubes[o].vol>1?this.variance(this.cubes[o]):0,r[a]=this.cubes[a].vol>1?this.variance(this.cubes[a]):0):(r[o]=0,a--),o=0;let s=r[0];for(let c=1;c<=a;c++)r[c]>s&&(s=r[c],o=c);if(s<=0){n=a+1;break}}return new Yt(t,n)}createResult(t){let r=[];for(let n=0;n<t;++n){let o=this.cubes[n],a=this.volume(o,this.weights);if(a>0){let s=Math.round(this.volume(o,this.momentsR)/a),c=Math.round(this.volume(o,this.momentsG)/a),h=Math.round(this.volume(o,this.momentsB)/a),m=255<<24|(s&255)<<16|(c&255)<<8|h&255;r.push(m)}}return r}variance(t){let r=this.volume(t,this.momentsR),n=this.volume(t,this.momentsG),o=this.volume(t,this.momentsB),a=this.moments[this.getIndex(t.r1,t.g1,t.b1)]-this.moments[this.getIndex(t.r1,t.g1,t.b0)]-this.moments[this.getIndex(t.r1,t.g0,t.b1)]+this.moments[this.getIndex(t.r1,t.g0,t.b0)]-this.moments[this.getIndex(t.r0,t.g1,t.b1)]+this.moments[this.getIndex(t.r0,t.g1,t.b0)]+this.moments[this.getIndex(t.r0,t.g0,t.b1)]-this.moments[this.getIndex(t.r0,t.g0,t.b0)],s=r*r+n*n+o*o,c=this.volume(t,this.weights);return a-s/c}cut(t,r){let n=this.volume(t,this.momentsR),o=this.volume(t,this.momentsG),a=this.volume(t,this.momentsB),s=this.volume(t,this.weights),c=this.maximize(t,U.RED,t.r0+1,t.r1,n,o,a,s),h=this.maximize(t,U.GREEN,t.g0+1,t.g1,n,o,a,s),m=this.maximize(t,U.BLUE,t.b0+1,t.b1,n,o,a,s),l,f=c.maximum,C=h.maximum,u=m.maximum;if(f>=C&&f>=u){if(c.cutLocation<0)return!1;l=U.RED}else C>=f&&C>=u?l=U.GREEN:l=U.BLUE;switch(r.r1=t.r1,r.g1=t.g1,r.b1=t.b1,l){case U.RED:t.r1=c.cutLocation,r.r0=t.r1,r.g0=t.g0,r.b0=t.b0;break;case U.GREEN:t.g1=h.cutLocation,r.r0=t.r0,r.g0=t.g1,r.b0=t.b0;break;case U.BLUE:t.b1=m.cutLocation,r.r0=t.r0,r.g0=t.g0,r.b0=t.b1;break;default:throw new Error("unexpected direction "+l)}return t.vol=(t.r1-t.r0)*(t.g1-t.g0)*(t.b1-t.b0),r.vol=(r.r1-r.r0)*(r.g1-r.g0)*(r.b1-r.b0),!0}maximize(t,r,n,o,a,s,c,h){let m=this.bottom(t,r,this.momentsR),l=this.bottom(t,r,this.momentsG),f=this.bottom(t,r,this.momentsB),C=this.bottom(t,r,this.weights),u=0,g=-1,d=0,b=0,I=0,p=0;for(let y=n;y<o;y++){if(d=m+this.top(t,r,y,this.momentsR),b=l+this.top(t,r,y,this.momentsG),I=f+this.top(t,r,y,this.momentsB),p=C+this.top(t,r,y,this.weights),p===0)continue;let D=(d*d+b*b+I*I)*1,M=p*1,S=D/M;d=a-d,b=s-b,I=c-I,p=h-p,p!==0&&(D=(d*d+b*b+I*I)*1,M=p*1,S+=D/M,S>u&&(u=S,g=y))}return new _t(g,u)}volume(t,r){return r[this.getIndex(t.r1,t.g1,t.b1)]-r[this.getIndex(t.r1,t.g1,t.b0)]-r[this.getIndex(t.r1,t.g0,t.b1)]+r[this.getIndex(t.r1,t.g0,t.b0)]-r[this.getIndex(t.r0,t.g1,t.b1)]+r[this.getIndex(t.r0,t.g1,t.b0)]+r[this.getIndex(t.r0,t.g0,t.b1)]-r[this.getIndex(t.r0,t.g0,t.b0)]}bottom(t,r,n){switch(r){case U.RED:return-n[this.getIndex(t.r0,t.g1,t.b1)]+n[this.getIndex(t.r0,t.g1,t.b0)]+n[this.getIndex(t.r0,t.g0,t.b1)]-n[this.getIndex(t.r0,t.g0,t.b0)];case U.GREEN:return-n[this.getIndex(t.r1,t.g0,t.b1)]+n[this.getIndex(t.r1,t.g0,t.b0)]+n[this.getIndex(t.r0,t.g0,t.b1)]-n[this.getIndex(t.r0,t.g0,t.b0)];case U.BLUE:return-n[this.getIndex(t.r1,t.g1,t.b0)]+n[this.getIndex(t.r1,t.g0,t.b0)]+n[this.getIndex(t.r0,t.g1,t.b0)]-n[this.getIndex(t.r0,t.g0,t.b0)];default:throw new Error("unexpected direction $direction")}}top(t,r,n,o){switch(r){case U.RED:return o[this.getIndex(n,t.g1,t.b1)]-o[this.getIndex(n,t.g1,t.b0)]-o[this.getIndex(n,t.g0,t.b1)]+o[this.getIndex(n,t.g0,t.b0)];case U.GREEN:return o[this.getIndex(t.r1,n,t.b1)]-o[this.getIndex(t.r1,n,t.b0)]-o[this.getIndex(t.r0,n,t.b1)]+o[this.getIndex(t.r0,n,t.b0)];case U.BLUE:return o[this.getIndex(t.r1,t.g1,n)]-o[this.getIndex(t.r1,t.g0,n)]-o[this.getIndex(t.r0,t.g1,n)]+o[this.getIndex(t.r0,t.g0,n)];default:throw new Error("unexpected direction $direction")}}getIndex(t,r,n){return(t<<St*2)+(t<<St+1)+t+(r<<St)+r+n}},jt=class{constructor(t=0,r=0,n=0,o=0,a=0,s=0,c=0){this.r0=t,this.r1=r,this.g0=n,this.g1=o,this.b0=a,this.b1=s,this.vol=c}},Yt=class{constructor(t,r){this.requestedCount=t,this.resultCount=r}},_t=class{constructor(t,r){this.cutLocation=t,this.maximum=r}};/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var gt=class{static quantize(t,r){let o=new Rt().quantize(t,r);return Bt.quantize(t,o,r)}};/**
 * @license
 * Copyright 2022 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var G=class{constructor(t){this.sourceColorArgb=t.sourceColorArgb,this.variant=t.variant,this.contrastLevel=t.contrastLevel,this.isDark=t.isDark,this.sourceColorHct=F.fromInt(t.sourceColorArgb),this.primaryPalette=t.primaryPalette,this.secondaryPalette=t.secondaryPalette,this.tertiaryPalette=t.tertiaryPalette,this.neutralPalette=t.neutralPalette,this.neutralVariantPalette=t.neutralVariantPalette,this.errorPalette=T.fromHueAndChroma(25,84)}static getRotatedHue(t,r,n){let o=t.hue;if(r.length!==n.length)throw new Error(`mismatch between hue length ${r.length} & rotations ${n.length}`);if(n.length===1)return _(t.hue+n[0]);let a=r.length;for(let s=0;s<=a-2;s++){let c=r[s],h=r[s+1];if(c<o&&o<h)return _(o+n[s])}return o}};/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var yt=class e{get primary(){return this.props.primary}get onPrimary(){return this.props.onPrimary}get primaryContainer(){return this.props.primaryContainer}get onPrimaryContainer(){return this.props.onPrimaryContainer}get secondary(){return this.props.secondary}get onSecondary(){return this.props.onSecondary}get secondaryContainer(){return this.props.secondaryContainer}get onSecondaryContainer(){return this.props.onSecondaryContainer}get tertiary(){return this.props.tertiary}get onTertiary(){return this.props.onTertiary}get tertiaryContainer(){return this.props.tertiaryContainer}get onTertiaryContainer(){return this.props.onTertiaryContainer}get error(){return this.props.error}get onError(){return this.props.onError}get errorContainer(){return this.props.errorContainer}get onErrorContainer(){return this.props.onErrorContainer}get background(){return this.props.background}get onBackground(){return this.props.onBackground}get surface(){return this.props.surface}get onSurface(){return this.props.onSurface}get surfaceVariant(){return this.props.surfaceVariant}get onSurfaceVariant(){return this.props.onSurfaceVariant}get outline(){return this.props.outline}get outlineVariant(){return this.props.outlineVariant}get shadow(){return this.props.shadow}get scrim(){return this.props.scrim}get inverseSurface(){return this.props.inverseSurface}get inverseOnSurface(){return this.props.inverseOnSurface}get inversePrimary(){return this.props.inversePrimary}static light(t){return e.lightFromCorePalette(X.of(t))}static dark(t){return e.darkFromCorePalette(X.of(t))}static lightContent(t){return e.lightFromCorePalette(X.contentOf(t))}static darkContent(t){return e.darkFromCorePalette(X.contentOf(t))}static lightFromCorePalette(t){return new e({primary:t.a1.tone(40),onPrimary:t.a1.tone(100),primaryContainer:t.a1.tone(90),onPrimaryContainer:t.a1.tone(10),secondary:t.a2.tone(40),onSecondary:t.a2.tone(100),secondaryContainer:t.a2.tone(90),onSecondaryContainer:t.a2.tone(10),tertiary:t.a3.tone(40),onTertiary:t.a3.tone(100),tertiaryContainer:t.a3.tone(90),onTertiaryContainer:t.a3.tone(10),error:t.error.tone(40),onError:t.error.tone(100),errorContainer:t.error.tone(90),onErrorContainer:t.error.tone(10),background:t.n1.tone(99),onBackground:t.n1.tone(10),surface:t.n1.tone(99),onSurface:t.n1.tone(10),surfaceVariant:t.n2.tone(90),onSurfaceVariant:t.n2.tone(30),outline:t.n2.tone(50),outlineVariant:t.n2.tone(80),shadow:t.n1.tone(0),scrim:t.n1.tone(0),inverseSurface:t.n1.tone(20),inverseOnSurface:t.n1.tone(95),inversePrimary:t.a1.tone(80)})}static darkFromCorePalette(t){return new e({primary:t.a1.tone(80),onPrimary:t.a1.tone(20),primaryContainer:t.a1.tone(30),onPrimaryContainer:t.a1.tone(90),secondary:t.a2.tone(80),onSecondary:t.a2.tone(20),secondaryContainer:t.a2.tone(30),onSecondaryContainer:t.a2.tone(90),tertiary:t.a3.tone(80),onTertiary:t.a3.tone(20),tertiaryContainer:t.a3.tone(30),onTertiaryContainer:t.a3.tone(90),error:t.error.tone(80),onError:t.error.tone(20),errorContainer:t.error.tone(30),onErrorContainer:t.error.tone(80),background:t.n1.tone(10),onBackground:t.n1.tone(90),surface:t.n1.tone(10),onSurface:t.n1.tone(90),surfaceVariant:t.n2.tone(30),onSurfaceVariant:t.n2.tone(80),outline:t.n2.tone(60),outlineVariant:t.n2.tone(30),shadow:t.n1.tone(0),scrim:t.n1.tone(0),inverseSurface:t.n1.tone(90),inverseOnSurface:t.n1.tone(20),inversePrimary:t.a1.tone(40)})}constructor(t){this.props=t}toJSON(){return{...this.props}}};/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 *//**
 * @license
 * Copyright 2023 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 *//**
 * @license
 * Copyright 2023 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 *//**
 * @license
 * Copyright 2022 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var Pt=class e extends G{constructor(t,r,n){super({sourceColorArgb:t.toInt(),variant:N.EXPRESSIVE,contrastLevel:n,isDark:r,primaryPalette:T.fromHueAndChroma(_(t.hue+240),40),secondaryPalette:T.fromHueAndChroma(G.getRotatedHue(t,e.hues,e.secondaryRotations),24),tertiaryPalette:T.fromHueAndChroma(G.getRotatedHue(t,e.hues,e.tertiaryRotations),32),neutralPalette:T.fromHueAndChroma(t.hue+15,8),neutralVariantPalette:T.fromHueAndChroma(t.hue+15,12)})}};Pt.hues=[0,21,51,121,151,191,271,321,360];Pt.secondaryRotations=[45,95,45,20,45,90,45,45,45];Pt.tertiaryRotations=[120,120,20,45,20,15,20,120,120];/**
 * @license
 * Copyright 2023 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 *//**
 * @license
 * Copyright 2022 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 *//**
 * @license
 * Copyright 2022 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 *//**
 * @license
 * Copyright 2022 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 *//**
 * @license
 * Copyright 2022 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var xt=class e extends G{constructor(t,r,n){super({sourceColorArgb:t.toInt(),variant:N.VIBRANT,contrastLevel:n,isDark:r,primaryPalette:T.fromHueAndChroma(t.hue,200),secondaryPalette:T.fromHueAndChroma(G.getRotatedHue(t,e.hues,e.secondaryRotations),24),tertiaryPalette:T.fromHueAndChroma(G.getRotatedHue(t,e.hues,e.tertiaryRotations),32),neutralPalette:T.fromHueAndChroma(t.hue,10),neutralVariantPalette:T.fromHueAndChroma(t.hue,12)})}};xt.hues=[0,41,61,101,131,181,251,301,360];xt.secondaryRotations=[18,15,10,12,15,18,15,12,12];xt.tertiaryRotations=[35,30,20,25,30,35,30,25,25];/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */var Me={desired:4,fallbackColorARGB:4282549748,filter:!0};function ke(e,t){return e.score>t.score?-1:e.score<t.score?1:0}var Z=class e{constructor(){}static score(t,r){let{desired:n,fallbackColorARGB:o,filter:a}={...Me,...r},s=[],c=new Array(360).fill(0),h=0;for(let[u,g]of t.entries()){let d=F.fromInt(u);s.push(d);let b=Math.floor(d.hue);c[b]+=g,h+=g}let m=new Array(360).fill(0);for(let u=0;u<360;u++){let g=c[u]/h;for(let d=u-14;d<u+16;d++){let b=Mt(d);m[b]+=g}}let l=new Array;for(let u of s){let g=Mt(Math.round(u.hue)),d=m[g];if(a&&(u.chroma<e.CUTOFF_CHROMA||d<=e.CUTOFF_EXCITED_PROPORTION))continue;let b=d*100*e.WEIGHT_PROPORTION,I=u.chroma<e.TARGET_CHROMA?e.WEIGHT_CHROMA_BELOW:e.WEIGHT_CHROMA_ABOVE,p=(u.chroma-e.TARGET_CHROMA)*I,y=b+p;l.push({hct:u,score:y})}l.sort(ke);let f=[];for(let u=90;u>=15;u--){f.length=0;for(let{hct:g}of l)if(f.find(b=>kt(g.hue,b.hue)<u)||f.push(g),f.length>=n)break;if(f.length>=n)break}let C=[];f.length===0&&C.push(o);for(let u of f)C.push(u.toInt());return C}};Z.TARGET_CHROMA=48;Z.WEIGHT_PROPORTION=.7;Z.WEIGHT_CHROMA_ABOVE=.3;Z.WEIGHT_CHROMA_BELOW=.1;Z.CUTOFF_CHROMA=5;Z.CUTOFF_EXCITED_PROPORTION=.01;/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */function Wt(e){let t=st(e),r=it(e),n=ct(e),o=[t.toString(16),r.toString(16),n.toString(16)];for(let[a,s]of o.entries())s.length===1&&(o[a]="0"+s);return"#"+o.join("")}function oe(e){e=e.replace("#","");let t=e.length===3,r=e.length===6,n=e.length===8;if(!t&&!r&&!n)throw new Error("unexpected hex "+e);let o=0,a=0,s=0;return t?(o=tt(e.slice(0,1).repeat(2)),a=tt(e.slice(1,2).repeat(2)),s=tt(e.slice(2,3).repeat(2))):r?(o=tt(e.slice(0,2)),a=tt(e.slice(2,4)),s=tt(e.slice(4,6))):n&&(o=tt(e.slice(2,4)),a=tt(e.slice(4,6)),s=tt(e.slice(6,8))),(255<<24|(o&255)<<16|(a&255)<<8|s&255)>>>0}function tt(e){return parseInt(e,16)}/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 *//**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */function ae(e,t=[]){let r=X.of(e);return{source:e,schemes:{light:yt.light(e),dark:yt.dark(e)},palettes:{primary:r.a1,secondary:r.a2,tertiary:r.a3,neutral:r.n1,neutralVariant:r.n2,error:r.error},customColors:t.map(n=>Ie(e,n))}}function Ie(e,t){let r=t.value,n=r,o=e;t.blend&&(r=Tt.harmonize(n,o));let s=X.of(r).a1;return{color:t,value:r,light:{color:s.tone(40),onColor:s.tone(100),colorContainer:s.tone(90),onColorContainer:s.tone(10)},dark:{color:s.tone(80),onColor:s.tone(20),colorContainer:s.tone(30),onColorContainer:s.tone(90)}}}/**
 * @license
 * Copyright 2021 Google LLC
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *      http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */return de(De);})();
