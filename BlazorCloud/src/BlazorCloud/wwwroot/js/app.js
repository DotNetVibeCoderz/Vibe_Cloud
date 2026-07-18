// BlazorCloud client helpers
window.bcloud = {
  getTheme: () => localStorage.getItem('bc-theme') || 'light',
  setTheme: (t) => {
    localStorage.setItem('bc-theme', t);
    document.documentElement.setAttribute('data-theme', t);
  },
  initTheme: () => {
    const t = localStorage.getItem('bc-theme') || (matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');
    document.documentElement.setAttribute('data-theme', t);
    localStorage.setItem('bc-theme', t);
    return t;
  },
  scrollToBottom: (el) => { const e = typeof el === 'string' ? document.getElementById(el) : el; if (e) e.scrollTop = e.scrollHeight; },

  charts: {},
  renderChart: (id, config) => {
    const el = document.getElementById(id);
    if (!el || !window.Chart) return;
    if (bcloud.charts[id]) { bcloud.charts[id].destroy(); delete bcloud.charts[id]; }
    const dark = document.documentElement.getAttribute('data-theme') === 'dark';
    Chart.defaults.global.defaultFontFamily = "'Space Grotesk', system-ui, sans-serif";
    Chart.defaults.global.defaultFontColor = dark ? '#a3a3b2' : '#6b6b6b';
    bcloud.charts[id] = new Chart(el.getContext('2d'), config);
  },
  playAudio: (dataUri) => { new Audio(dataUri).play(); },
  downloadFile: (name, dataUri) => {
    const a = document.createElement('a'); a.href = dataUri; a.download = name;
    document.body.appendChild(a); a.click(); a.remove();
  },

  // D3 force-directed infrastructure topology
  renderTopology: (elId, data) => {
    const el = document.getElementById(elId);
    if (!el || !window.d3) return;
    el.innerHTML = '';
    const width = el.clientWidth || 600, height = 300;
    const dark = document.documentElement.getAttribute('data-theme') === 'dark';
    const stroke = dark ? '#f1efe9' : '#1a1a1a';
    const colors = { cloud: '#ffd166', cluster: '#7c9ef5', vm: '#7ddba3', gpu: '#c3a6f7', db: '#79d6d0', storage: '#f7a6cb' };

    const svg = d3.select(el).append('svg').attr('width', width).attr('height', height);
    const sim = d3.forceSimulation(data.nodes)
      .force('link', d3.forceLink(data.links).id(d => d.id).distance(70))
      .force('charge', d3.forceManyBody().strength(-220))
      .force('center', d3.forceCenter(width / 2, height / 2))
      .force('collision', d3.forceCollide(28));

    const link = svg.append('g').selectAll('line').data(data.links).join('line')
      .attr('stroke', stroke).attr('stroke-width', 1.5).attr('stroke-dasharray', '4 3').attr('opacity', .5);

    const node = svg.append('g').selectAll('g').data(data.nodes).join('g')
      .call(d3.drag()
        .on('start', (e, d) => { if (!e.active) sim.alphaTarget(.3).restart(); d.fx = d.x; d.fy = d.y; })
        .on('drag', (e, d) => { d.fx = e.x; d.fy = e.y; })
        .on('end', (e, d) => { if (!e.active) sim.alphaTarget(0); d.fx = null; d.fy = null; }));

    node.append('circle')
      .attr('r', d => d.type === 'cloud' ? 24 : 16)
      .attr('fill', d => colors[d.type] || '#ccc')
      .attr('stroke', stroke).attr('stroke-width', 2);
    node.append('text').text(d => d.icon || '☁️')
      .attr('text-anchor', 'middle').attr('dy', 5).style('font-size', d => d.type === 'cloud' ? '18px' : '13px');
    node.append('text').text(d => d.label)
      .attr('text-anchor', 'middle').attr('dy', d => d.type === 'cloud' ? 40 : 32)
      .style('font-size', '10px').style('font-weight', '600').style('fill', stroke);
    node.append('title').text(d => d.label + (d.status ? ' — ' + d.status : ''));

    sim.on('tick', () => {
      link.attr('x1', d => d.source.x).attr('y1', d => d.source.y).attr('x2', d => d.target.x).attr('y2', d => d.target.y);
      node.attr('transform', d => `translate(${Math.max(20, Math.min(width - 20, d.x))},${Math.max(20, Math.min(height - 20, d.y))})`);
    });
  }
};
